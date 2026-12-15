using System.Globalization;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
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
    private const float ScrollBarInsetBottom = 2f;
    private const float HorizontalExtentTrailingPadding = 24f;
    private const int MaxBracketScanDistance = 20000;
    private const int MaxCachedTokenLines = 512;

    private readonly MacUndoRedoStack<CodeSnapshot> _undoStack = new(120);
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();
    private readonly MacScrollBar _scrollBar;
    private readonly MacScrollBar _horizontalScrollBar;
    private readonly List<LineRecord> _lines = new();
    private readonly List<VisualLineRecord> _visualLines = new();
    private readonly List<FindMatchSpan> _findMatches = new();
    private readonly Dictionary<int, IReadOnlyList<MacCodeToken>> _tokenCache = new();

    private string _text = string.Empty;
    private long _textVersion;
    private string? _placeholder;
    private MacCodeLanguage _language = MacCodeLanguage.CSharp;
    private bool _showLineNumbers = true;
    private bool _highlightCurrentLine = true;
    private bool _highlightMatchingBrackets = true;
    private bool _enableLigatures = true;
    private bool _wordWrap;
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
    private float _scrollOffsetX;
    private bool _syncingScrollBar;
    private bool _syncingHorizontalScrollBar;
    private bool _isSelectingWithPointer;
    private double _caretTimer;
    private bool _caretVisible = true;
    private string _imeCompositionText = string.Empty;
    private int _imeCursorIndex;

    // Horizontal extent & soft-wrap layout caches
    private bool _maxLineWidthDirty = true;
    private float _cachedMaxLineWidth;
    private float _cachedMaxLineFontSize = float.NaN;
    private string? _cachedMaxLineFontFamily;
    private int _cachedMaxLineTabSize = -1;
    private bool _cachedMaxLineLigatures;
    private IMacTextMeasurer? _cachedMaxLineMeasurer;

    private long _wrappedTextVersion = -1;
    private float _wrappedViewportWidth = float.NaN;
    private float _wrappedFontSize = float.NaN;
    private string? _wrappedFontFamily;
    private int _wrappedTabSize = -1;
    private bool _wrappedLigatures;
    private IMacTextMeasurer? _wrappedMeasurer;

    // Built-in Find & Replace state
    private bool _isFindBarOpen;
    private bool _isReplaceMode;
    private string _findQuery = string.Empty;
    private string _replaceQuery = string.Empty;
    private bool _findMatchCase;
    private bool _findWholeWord;
    private int _activeFindMatchIndex = -1;
    private FindBarFocusField _findBarFocusField = FindBarFocusField.None;
    private int _findQueryCaret;
    private int _replaceQueryCaret;
    private bool _findQuerySelectAll;
    private bool _replaceQuerySelectAll;
    private FindBarButtonKind _hoveredFindButton = FindBarButtonKind.None;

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

        _horizontalScrollBar = new MacScrollBar
        {
            Orientation = MacOrientation.Horizontal,
            AutoHide = true,
            IsHitTestVisible = false
        };
        _horizontalScrollBar.OffsetChanged += OnHorizontalScrollBarOffsetChanged;
        AddChild(_horizontalScrollBar);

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
            _textVersion++;
            _undoStack.Clear();
            ClearImeCompositionState();
            InvalidateLayoutCaches();
            RebuildLineIndex();
            _caretIndex = MathHelper.Clamp(_caretIndex, 0, _text.Length);
            _selection = MacTextSelection.CaretAt(_caretIndex);
            _preferredColumn = -1;
            UpdateCaretLineColumn(raiseEvent: true);
            RebuildFindMatches();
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
            InvalidateWrappedLinesCache();
            SyncScrollMetrics();
            EnsureCaretVisible();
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
            InvalidateLayoutCaches();
            SyncScrollMetrics();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Controls soft word-wrapping of long source lines to the viewport width.
    /// Defaults to <see langword="false"/> for code editors so long lines scroll horizontally.
    /// </summary>
    public bool WordWrap
    {
        get => _wordWrap;
        set
        {
            if (_wordWrap == value)
                return;
            _wordWrap = value;
            if (_wordWrap)
            {
                _scrollOffsetX = 0f;
                _syncingHorizontalScrollBar = true;
                try
                {
                    _horizontalScrollBar.Offset = 0f;
                }
                finally
                {
                    _syncingHorizontalScrollBar = false;
                }
            }
            InvalidateWrappedLinesCache();
            SyncScrollMetrics();
            EnsureCaretVisible();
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
            {
                ClearImeCompositionState();
                if (_findBarFocusField == FindBarFocusField.Replace)
                    _findBarFocusField = FindBarFocusField.Find;
            }
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Number of spaces per tab stop (clamped to <c>[1, 16]</c>, default <c>4</c>) used for
    /// visual <c>\t</c> column alignment, <c>Tab</c> indentation, and <c>Shift+Tab</c> unindentation.
    /// </summary>
    public int TabSize
    {
        get => _tabSize;
        set
        {
            int clamped = MathHelper.Clamp(value, 1, 16);
            if (_tabSize == clamped)
                return;
            _tabSize = clamped;
            InvalidateLayoutCaches();
            SyncScrollMetrics();
            EnsureCaretVisible();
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
            InvalidateLayoutCaches();
            SyncScrollMetrics();
            EnsureCaretVisible();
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
            InvalidateLayoutCaches();
            SyncScrollMetrics();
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
            float safe = float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
            float clamped = MathHelper.Clamp(safe, 0f, ComputeMaxScrollOffsetY());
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

    /// <summary>
    /// Horizontal scroll offset in DIPs when <see cref="WordWrap"/> is <see langword="false"/>.
    /// Always clamped to <c>0</c> when <see cref="WordWrap"/> is <see langword="true"/>.
    /// </summary>
    public float ScrollOffsetX
    {
        get => _scrollOffsetX;
        set
        {
            float safe = float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
            float viewportW = GetViewportWidthFallback(GetGutterWidth());
            float extentW = _wordWrap ? viewportW : Math.Max(viewportW, GetMaxLinePixelWidth());
            float maxScrollX = _wordWrap ? 0f : Math.Max(0f, extentW - viewportW);
            float clamped = _wordWrap ? 0f : MathHelper.Clamp(safe, 0f, maxScrollX);
            if (MathHelper.Approximately(_scrollOffsetX, clamped))
                return;

            _scrollOffsetX = clamped;
            if (!_syncingHorizontalScrollBar)
            {
                _syncingHorizontalScrollBar = true;
                try
                {
                    _horizontalScrollBar.ViewportSize = viewportW;
                    _horizontalScrollBar.ExtentSize = extentW;
                    _horizontalScrollBar.Offset = _scrollOffsetX;
                    _horizontalScrollBar.IsHitTestVisible = !_wordWrap && _horizontalScrollBar.CanScroll;
                }
                finally
                {
                    _syncingHorizontalScrollBar = false;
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

    public MacScrollBar HorizontalScrollBar => _horizontalScrollBar;

    /// <summary>
    /// Indicates whether the built-in Find / Replace overlay bar is currently open.
    /// </summary>
    public bool IsFindBarOpen
    {
        get => _isFindBarOpen;
        set
        {
            if (value)
            {
                if (!_isFindBarOpen)
                    OpenFind();
            }
            else
            {
                CloseFindReplace();
            }
        }
    }

    /// <summary>
    /// Indicates whether the Find overlay bar is expanded to show Replace controls.
    /// </summary>
    public bool IsReplaceMode
    {
        get => _isReplaceMode;
        set
        {
            if (_isReplaceMode == value)
                return;
            _isReplaceMode = value;
            if (!_isReplaceMode && _findBarFocusField == FindBarFocusField.Replace)
                _findBarFocusField = FindBarFocusField.Find;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Active search query used by the built-in Find &amp; Replace bar.
    /// </summary>
    public string FindQuery
    {
        get => _findQuery;
        set
        {
            string next = SanitizeFindReplaceQuery(value);
            if (string.Equals(_findQuery, next, StringComparison.Ordinal))
                return;
            _findQuery = next;
            _findQueryCaret = _findQuery.Length;
            _findQuerySelectAll = false;
            RebuildFindMatches();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Active replacement string used by <see cref="ReplaceCurrent"/> and <see cref="ReplaceAll"/>.
    /// </summary>
    public string ReplaceQuery
    {
        get => _replaceQuery;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_replaceQuery, next, StringComparison.Ordinal))
                return;
            _replaceQuery = next;
            _replaceQueryCaret = _replaceQuery.Length;
            _replaceQuerySelectAll = false;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, Find &amp; Replace performs case-sensitive ordinal matching.
    /// </summary>
    public bool FindMatchCase
    {
        get => _findMatchCase;
        set
        {
            if (_findMatchCase == value)
                return;
            _findMatchCase = value;
            RebuildFindMatches();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, Find &amp; Replace matches whole identifier words only.
    /// </summary>
    public bool FindWholeWord
    {
        get => _findWholeWord;
        set
        {
            if (_findWholeWord == value)
                return;
            _findWholeWord = value;
            RebuildFindMatches();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Total number of matches for <see cref="FindQuery"/> across the document.
    /// </summary>
    public int FindMatchCount => _findMatches.Count;

    /// <summary>
    /// Zero-based index of the currently active Find match, or <c>-1</c> when no matches exist.
    /// </summary>
    public int ActiveFindMatchIndex => _activeFindMatchIndex;

    /// <summary>
    /// Opens the built-in Find overlay bar (Ctrl+F), optionally initializing <see cref="FindQuery"/>.
    /// When <paramref name="initialQuery"/> is <see langword="null"/> and the active selection is non-empty
    /// and single-line, <see cref="FindQuery"/> is automatically populated from <see cref="SelectedText"/>.
    /// </summary>
    public void OpenFind(string? initialQuery = null)
    {
        bool wasOpen = _isFindBarOpen;
        _isFindBarOpen = true;
        _isReplaceMode = false;
        ApplyInitialFindQuery(initialQuery, preserveExistingWhenAlreadyOpen: wasOpen);
        _findBarFocusField = FindBarFocusField.Find;
        _findQueryCaret = _findQuery.Length;
        RebuildFindMatches();
        if (_activeFindMatchIndex >= 0 && _activeFindMatchIndex < _findMatches.Count)
        {
            SelectFindMatch(_activeFindMatchIndex);
        }
        ResetCaretBlink();
        InvalidateVisual();
    }

    /// <summary>
    /// Opens the built-in Find &amp; Replace overlay bar (Ctrl+H), optionally initializing <see cref="FindQuery"/>.
    /// When <paramref name="initialQuery"/> is <see langword="null"/> and the active selection is non-empty
    /// and single-line, <see cref="FindQuery"/> is automatically populated from <see cref="SelectedText"/>.
    /// </summary>
    public void OpenReplace(string? initialQuery = null)
    {
        bool wasOpen = _isFindBarOpen;
        _isFindBarOpen = true;
        _isReplaceMode = true;
        ApplyInitialFindQuery(initialQuery, preserveExistingWhenAlreadyOpen: wasOpen);
        _findBarFocusField = (!_isReadOnly && _findQuery.Length > 0)
            ? FindBarFocusField.Replace
            : FindBarFocusField.Find;
        _findQueryCaret = _findQuery.Length;
        _replaceQueryCaret = _replaceQuery.Length;
        RebuildFindMatches();
        if (_activeFindMatchIndex >= 0 && _activeFindMatchIndex < _findMatches.Count)
        {
            SelectFindMatch(_activeFindMatchIndex);
        }
        ResetCaretBlink();
        InvalidateVisual();
    }

    /// <summary>
    /// Closes the built-in Find &amp; Replace overlay bar and restores keyboard focus to the code surface.
    /// </summary>
    public void CloseFindReplace()
    {
        if (!_isFindBarOpen && !_isReplaceMode && _findBarFocusField == FindBarFocusField.None)
            return;

        _isFindBarOpen = false;
        _isReplaceMode = false;
        _findBarFocusField = FindBarFocusField.None;
        _hoveredFindButton = FindBarButtonKind.None;
        ResetCaretBlink();
        InvalidateVisual();
    }

    /// <summary>
    /// Selects and scrolls to the next match for <see cref="FindQuery"/>, wrapping around to the start.
    /// </summary>
    public bool FindNext()
    {
        if (_findQuery.Length == 0 || _findMatches.Count == 0)
        {
            _activeFindMatchIndex = -1;
            return false;
        }

        int nextIndex;
        if (_activeFindMatchIndex >= 0 && _activeFindMatchIndex < _findMatches.Count)
        {
            nextIndex = (_activeFindMatchIndex + 1) % _findMatches.Count;
        }
        else
        {
            nextIndex = FindFirstMatchIndexAtOrAfter(_selection.End);
        }

        _activeFindMatchIndex = nextIndex;
        SelectFindMatch(nextIndex);
        InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Selects and scrolls to the previous match for <see cref="FindQuery"/>, wrapping around to the end.
    /// </summary>
    public bool FindPrevious()
    {
        if (_findQuery.Length == 0 || _findMatches.Count == 0)
        {
            _activeFindMatchIndex = -1;
            return false;
        }

        int prevIndex;
        if (_activeFindMatchIndex >= 0 && _activeFindMatchIndex < _findMatches.Count)
        {
            prevIndex = (_activeFindMatchIndex - 1 + _findMatches.Count) % _findMatches.Count;
        }
        else
        {
            prevIndex = FindLastMatchIndexBefore(_selection.Start);
        }

        _activeFindMatchIndex = prevIndex;
        SelectFindMatch(prevIndex);
        InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Replaces the active Find match with <see cref="ReplaceQuery"/> as a single undoable edit
    /// and advances to the next remaining match.
    /// </summary>
    public bool ReplaceCurrent()
    {
        if (!IsEnabled || _isReadOnly || _findQuery.Length == 0 || _findMatches.Count == 0)
            return false;

        int targetIdx = (_activeFindMatchIndex >= 0 && _activeFindMatchIndex < _findMatches.Count)
            ? _activeFindMatchIndex
            : 0;
        FindMatchSpan match = _findMatches[targetIdx];
        string replacement = MacInputHelpers.NormalizeLineEndings(_replaceQuery);
        string nextText = _text.Substring(0, match.Start) + replacement + _text.Substring(match.End);
        int newCaret = match.Start + replacement.Length;

        CommitEdit(nextText, newCaret);

        if (_findMatches.Count > 0)
        {
            _activeFindMatchIndex = FindFirstMatchIndexAtOrAfter(newCaret);
            SelectFindMatch(_activeFindMatchIndex);
            InvalidateVisual();
        }

        return true;
    }

    /// <summary>
    /// Replaces all occurrences matching <see cref="FindQuery"/> with <see cref="ReplaceQuery"/>
    /// in a single atomic undo step, returning the number of replacements performed.
    /// </summary>
    public int ReplaceAll()
    {
        if (!IsEnabled || _isReadOnly || _findQuery.Length == 0 || _findMatches.Count == 0)
            return 0;

        int count = _findMatches.Count;
        string replacement = MacInputHelpers.NormalizeLineEndings(_replaceQuery);
        int estimatedCapacity = Math.Max(0, _text.Length + count * (replacement.Length - _findQuery.Length));
        var sb = new StringBuilder(estimatedCapacity);

        int lastPos = 0;
        int lastReplacedEnd = 0;
        for (int i = 0; i < count; i++)
        {
            FindMatchSpan match = _findMatches[i];
            if (match.Start > lastPos)
                sb.Append(_text, lastPos, match.Start - lastPos);
            sb.Append(replacement);
            lastReplacedEnd = sb.Length;
            lastPos = match.End;
        }

        if (lastPos < _text.Length)
            sb.Append(_text, lastPos, _text.Length - lastPos);

        string nextText = sb.ToString();
        CommitEdit(nextText, lastReplacedEnd);
        return count;
    }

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
        if (!_undoStack.TryUndo(new CodeSnapshot(_text, _caretIndex, _selection), out CodeSnapshot previous))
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
        if (!_undoStack.TryRedo(new CodeSnapshot(_text, _caretIndex, _selection), out CodeSnapshot next))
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

        if (_isFindBarOpen && TryComputeFindBarLayout(out FindBarLayout findLayout) && findLayout.PanelRect.Contains(localPoint))
            return this;

        if (_scrollBar.IsVisible && _scrollBar.CanScroll)
        {
            MacElement? barHit = _scrollBar.HitTest(localPoint);
            if (barHit != null)
                return barHit;
        }

        if (!_wordWrap && _horizontalScrollBar.IsVisible && _horizontalScrollBar.CanScroll)
        {
            MacElement? hBarHit = _horizontalScrollBar.HitTest(localPoint);
            if (hBarHit != null)
                return hBarHit;
        }

        return this;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        if (_isFindBarOpen && TryComputeFindBarLayout(out FindBarLayout findLayout) && findLayout.PanelRect.Contains(e.Position))
        {
            if (e.Button == MacPointerButton.Left)
            {
                HandleFindBarPointerPressed(e.Position, findLayout);
            }
            e.Handled = true;
            return;
        }

        if (_findBarFocusField != FindBarFocusField.None)
        {
            _findBarFocusField = FindBarFocusField.None;
        }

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
        if (e == null || !IsEnabled)
            return;

        if (_isSelectingWithPointer)
        {
            int hitIndex = HitTestCharacterIndex(e.Position);
            Selection = _selection.ExtendTo(hitIndex);
            _preferredColumn = -1;
            EnsureCaretVisible();
            e.Handled = true;
            return;
        }

        if (_isFindBarOpen)
        {
            FindBarButtonKind nextHover = HitTestFindBarButton(e.Position);
            if (_hoveredFindButton != nextHover)
            {
                _hoveredFindButton = nextHover;
                InvalidateVisual();
            }
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredFindButton != FindBarButtonKind.None)
        {
            _hoveredFindButton = FindBarButtonKind.None;
            InvalidateVisual();
        }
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
        if (e == null || !IsEnabled)
            return;

        float deltaX = e.DeltaX;
        float deltaY = e.DeltaY;
        bool shiftHeld = MacInputHelpers.HasShiftModifier(e.Modifiers);

        // Shift + vertical mouse wheel scrolls horizontally when WordWrap is disabled
        if (shiftHeld && !_wordWrap && Math.Abs(deltaX) < 0.001f && Math.Abs(deltaY) > 0.001f)
        {
            deltaX = deltaY;
            deltaY = 0f;
        }

        bool handled = false;

        if (!_wordWrap && Math.Abs(deltaX) > 0.001f)
        {
            float maxScrollX = ComputeMaxScrollOffsetX();
            if (maxScrollX > 0.5f)
            {
                float beforeX = _scrollOffsetX;
                ScrollOffsetX = _scrollOffsetX - deltaX * ScrollWheelStep;
                if (!MathHelper.Approximately(beforeX, _scrollOffsetX))
                {
                    _horizontalScrollBar.WakeOverlay();
                    handled = true;
                }
            }
        }

        if (Math.Abs(deltaY) > 0.001f)
        {
            float maxScrollY = ComputeMaxScrollOffsetY();
            if (maxScrollY > 0.5f)
            {
                float beforeY = _scrollOffsetY;
                ScrollOffsetY = _scrollOffsetY - deltaY * ScrollWheelStep;
                if (!MathHelper.Approximately(beforeY, _scrollOffsetY))
                {
                    _scrollBar.WakeOverlay();
                    handled = true;
                }
            }
        }

        if (handled)
            e.Handled = true;
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (e == null || !IsEnabled || string.IsNullOrEmpty(e.Text))
            return;

        if (_isFindBarOpen && _findBarFocusField != FindBarFocusField.None)
        {
            HandleFindBarTextInput(e.Text);
            e.Handled = true;
            return;
        }

        if (_isReadOnly)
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

        if (_wordWrap)
            EnsureVisualLinesBuilt(codeViewport.Width);

        bool hasComposition = _imeCompositionText.Length > 0;
        int anchorIndex = hasComposition && !_selection.IsEmpty
            ? MathHelper.Clamp(_selection.Start, 0, _text.Length)
            : MathHelper.Clamp(_caretIndex, 0, _text.Length);

        int activeVisLine = FindVisualLineForIndex(anchorIndex);
        VisualLineRecord vis = GetVisualLine(activeVisLine);
        string lineText = vis.Length > 0 ? _text.Substring(vis.Start, vis.Length) : string.Empty;

        string measuredLine;
        int visualCol;
        if (hasComposition)
        {
            int insertStart = MathHelper.Clamp(anchorIndex - vis.Start, 0, lineText.Length);
            int insertEnd = !_selection.IsEmpty
                ? MathHelper.Clamp(Math.Min(_selection.End, vis.End) - vis.Start, insertStart, lineText.Length)
                : insertStart;
            measuredLine = lineText.Substring(0, insertStart) + _imeCompositionText + lineText.Substring(insertEnd);
            visualCol = insertStart + MathHelper.Clamp(_imeCursorIndex, 0, _imeCompositionText.Length);
        }
        else
        {
            measuredLine = lineText;
            visualCol = MathHelper.Clamp(_caretIndex - vis.Start, 0, lineText.Length);
        }

        MacTheme theme = EffectiveTheme;
        MacTextStyle baseStyle = BuildCodeTextStyle(theme, theme.LabelColor);
        float caretOffsetX = MeasurePrefixWithTabs(measuredLine, visualCol, baseStyle);
        float contentOriginX = codeViewport.X - (_wordWrap ? 0f : _scrollOffsetX);
        float caretX = MathHelper.Clamp(contentOriginX + caretOffsetX, codeViewport.Left, codeViewport.Right);
        float lineY = codeViewport.Y + activeVisLine * lineHeight - _scrollOffsetY;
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

        // Global Find & Replace shortcuts work regardless of whether the Find bar input or code surface is focused
        if (primary && e.Key == MacKey.F)
        {
            OpenFind();
            e.Handled = true;
            return;
        }

        if (primary && e.Key == MacKey.H)
        {
            OpenReplace();
            e.Handled = true;
            return;
        }

        if (e.Key == MacKey.F3)
        {
            if (shift) FindPrevious();
            else FindNext();
            e.Handled = true;
            return;
        }

        if (e.Key == MacKey.Escape && _isFindBarOpen)
        {
            CloseFindReplace();
            e.Handled = true;
            return;
        }

        if (_isFindBarOpen && _findBarFocusField != FindBarFocusField.None)
        {
            if (HandleFindBarKeyDown(e, primary, shift))
                return;
        }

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
                    if (shift)
                    {
                        UnindentSelectionOrCurrentLine();
                    }
                    else
                    {
                        string spaces = new(' ', _tabSize);
                        CommitEdit(_selection.ReplaceSelection(_text, spaces, out int newCaret), newCaret);
                    }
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

    private bool HasActiveCaretBlink =>
        IsFocused && IsEnabled && (!_isReadOnly || (_isFindBarOpen && _findBarFocusField == FindBarFocusField.Find));

    public override bool HasActiveAnimation => HasActiveCaretBlink || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        HasActiveCaretBlink ? ComputePeriodicWakeDelay(_caretTimer, 0.53) : (double?)null;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!HasActiveCaretBlink || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        bool prevVisible = _caretVisible;
        _caretTimer += deltaTime;
        if (_caretTimer >= 0.53)
        {
            _caretTimer %= 0.53;
            _caretVisible = !_caretVisible;
        }

        if (prevVisible != _caretVisible)
        {
            if (_isFindBarOpen && _findBarFocusField != FindBarFocusField.None)
                InvalidateVisual();
            else
                InvalidateCaretVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 460f : availableSize.Width;
        float h = float.IsInfinity(availableSize.Height) ? 240f : Math.Max(72f, availableSize.Height);
        _scrollBar.Measure(new MacSize(10f, Math.Max(0f, h - 6f)));
        _horizontalScrollBar.Measure(new MacSize(Math.Max(0f, w - GetGutterWidth() - 6f), 10f));
        return new MacSize(w, h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        SyncScrollMetrics();
        ArrangeScrollBars(bounds);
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

        // 2. Sync metrics, visual line layout (when WordWrap is enabled), and scrollbars
        float lineHeight = ResolveLineHeight();
        float gutterW = GetGutterWidth();
        SyncScrollMetrics();
        MacRect codeViewport = GetCodeViewportRect(gutterW);
        if (_wordWrap)
            EnsureVisualLinesBuilt(codeViewport.Width);

        MacTextStyle baseStyle = BuildCodeTextStyle(theme, theme.LabelColor);
        bool hasBracketMatch = TryFindMatchingBracket(out int bracketA, out int bracketB);
        float contentOriginX = codeViewport.X - (_wordWrap ? 0f : _scrollOffsetX);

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

            // 3. Clipped virtualized code & gutter rows
            canvas.Save();
            try
            {
                if (!codeViewport.IsEmpty)
                {
                    canvas.ClipRect(new MacRect(
                        Bounds.X + 1f,
                        codeViewport.Y,
                        Math.Max(0f, Bounds.Width - 2f),
                        codeViewport.Height));
                }

                int totalVisualLines = VisualLineCount;
                int firstVisible = Math.Max(0, (int)Math.Floor(_scrollOffsetY / lineHeight));
                int visibleBudget = (int)Math.Ceiling(Math.Max(lineHeight, codeViewport.Height) / lineHeight) + 1;
                int lastVisible = Math.Min(totalVisualLines - 1, firstVisible + visibleBudget);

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
                MacColor findMatchFill = ApplyElementOpacity(
                    theme.IsDark
                        ? MacColor.FromRgba(255, 214, 10, 0.30)
                        : MacColor.FromRgba(255, 214, 10, 0.44));
                MacColor findMatchBorder = ApplyElementOpacity(MacColor.FromRgba(255, 196, 0, 0.68));
                MacColor activeFindFill = ApplyElementOpacity(
                    theme.IsDark
                        ? MacColor.FromRgba(255, 149, 0, 0.64)
                        : MacColor.FromRgba(255, 149, 0, 0.58));
                MacColor activeFindBorder = ApplyElementOpacity(MacColor.FromRgba(255, 122, 0, 0.96));
                MacColor bracketFill = ApplyElementOpacity(
                    theme.IsDark
                        ? theme.AccentColor.WithOpacity(0.22)
                        : theme.AccentColor.WithOpacity(0.16));
                MacColor bracketStroke = ApplyElementOpacity(theme.AccentColor.WithOpacity(0.75));

                bool hasComposition = IsFocused && IsEnabled && !_isReadOnly && _imeCompositionText.Length > 0;
                int compositionAnchor = hasComposition && !_selection.IsEmpty
                    ? MathHelper.Clamp(_selection.Start, 0, _text.Length)
                    : MathHelper.Clamp(_caretIndex, 0, _text.Length);
                int compositionVisLine = hasComposition ? FindVisualLineForIndex(compositionAnchor) : -1;
                int compositionLogicalLine = hasComposition ? FindLineForIndex(compositionAnchor) : -1;
                int activeCaretVisLine = FindVisualLineForIndex(_caretIndex);
                bool showCodeCaret = IsFocused && _caretVisible && IsEnabled && !_isReadOnly &&
                                     (!_isFindBarOpen || _findBarFocusField == FindBarFocusField.None);

                float codeClipLeft = Bounds.X + gutterW + 1f;
                float codeClipRight = Bounds.Right - 1f;
                MacRect codeClipRect = new(
                    codeClipLeft,
                    codeViewport.Y,
                    Math.Max(0f, codeClipRight - codeClipLeft),
                    codeViewport.Height);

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

                    canvas.Save();
                    try
                    {
                        if (!codeClipRect.IsEmpty)
                            canvas.ClipRect(codeClipRect);

                        string ph = Placeholder;
                        if (!string.IsNullOrEmpty(ph))
                        {
                            MacTextStyle phStyle = BuildCodeTextStyle(theme, theme.TertiaryLabelColor);
                            canvas.DrawText(ph, new MacRect(codeViewport.X, codeViewport.Y, codeViewport.Width, lineHeight), phStyle);
                        }

                        if (showCodeCaret)
                            DrawCaret(canvas, codeViewport.X + 0.5f, codeViewport.Y, lineHeight, theme.AccentColor);
                    }
                    finally
                    {
                        canvas.Restore();
                    }
                }
                else
                {
                    // Pass 1: active-line highlight bands & fixed line-number gutter
                    for (int visIdx = firstVisible; visIdx <= lastVisible; visIdx++)
                    {
                        VisualLineRecord vis = GetVisualLine(visIdx);
                        float y = codeViewport.Y + visIdx * lineHeight - _scrollOffsetY;
                        if (y + lineHeight < Bounds.Top - lineHeight || y > Bounds.Bottom + lineHeight)
                            continue;

                        bool isActiveLogicalLine = hasComposition
                            ? (vis.LogicalLineIndex == compositionLogicalLine)
                            : (vis.LogicalLineIndex == _caretLine);

                        if (_highlightCurrentLine && isActiveLogicalLine)
                        {
                            canvas.DrawRect(
                                new MacRect(Bounds.X + 1f, y, Math.Max(0f, Bounds.Width - 2f), lineHeight),
                                new MacSolidBrush(activeLineFill));
                        }

                        if (_showLineNumbers && gutterW > 0f && vis.IsFirstOfLogical)
                        {
                            DrawGutterNumber(canvas, gutterW, y, lineHeight, vis.LogicalLineIndex + 1, isActive: isActiveLogicalLine, theme);
                        }
                    }

                    // Pass 2: horizontally clipped code surface (highlights, selection, brackets, tokens, caret)
                    bool drawFindHighlights = _isFindBarOpen && _findMatches.Count > 0;
                    bool drawLegacyQuery = !string.IsNullOrEmpty(_highlightQuery) &&
                                           (!drawFindHighlights || !string.Equals(_highlightQuery, _findQuery, StringComparison.OrdinalIgnoreCase));

                    canvas.Save();
                    try
                    {
                        if (!codeClipRect.IsEmpty)
                            canvas.ClipRect(codeClipRect);

                        for (int visIdx = firstVisible; visIdx <= lastVisible; visIdx++)
                        {
                            VisualLineRecord vis = GetVisualLine(visIdx);
                            float y = codeViewport.Y + visIdx * lineHeight - _scrollOffsetY;
                            if (y + lineHeight < Bounds.Top - lineHeight || y > Bounds.Bottom + lineHeight)
                                continue;

                            LineRecord logicalRec = _lines[vis.LogicalLineIndex];
                            string sliceText = vis.Length > 0 ? _text.Substring(vis.Start, vis.Length) : string.Empty;
                            bool isCompositionRow = hasComposition && visIdx == compositionVisLine;

                            if (isCompositionRow)
                            {
                                int insertStart = MathHelper.Clamp(compositionAnchor - vis.Start, 0, sliceText.Length);
                                int insertEnd = !_selection.IsEmpty
                                    ? MathHelper.Clamp(Math.Min(_selection.End, vis.End) - vis.Start, insertStart, sliceText.Length)
                                    : insertStart;

                                string composedLine = sliceText.Substring(0, insertStart) + _imeCompositionText + sliceText.Substring(insertEnd);
                                if (composedLine.Length > 0)
                                {
                                    IReadOnlyList<MacCodeToken> composedTokens = MacCodeSyntaxTokenizer.TokenizeLine(
                                        composedLine,
                                        _language,
                                        logicalRec.StartsInMultiLineState,
                                        out _);
                                    DrawTokenList(canvas, composedLine, composedTokens, contentOriginX, y, lineHeight, baseStyle, theme);
                                }

                                // Crisp macOS IME pre-edit underline under the active composition span
                                float u0 = MeasurePrefixWithTabs(canvas, composedLine, insertStart, baseStyle);
                                float u1 = Math.Max(u0 + 2f, MeasurePrefixWithTabs(canvas, composedLine, insertStart + _imeCompositionText.Length, baseStyle));
                                float underlineY = y + lineHeight - 2.5f;
                                MacColor underlineColor = theme.AccentColor.WithOpacity(theme.IsDark ? 0.85 : 0.78);
                                canvas.DrawLine(
                                    new MacPoint(contentOriginX + u0, underlineY),
                                    new MacPoint(contentOriginX + u1, underlineY),
                                    ApplyElementOpacity(underlineColor),
                                    1.5f,
                                    roundCap: true);

                                if (_caretVisible)
                                {
                                    int visualCol = insertStart + MathHelper.Clamp(_imeCursorIndex, 0, _imeCompositionText.Length);
                                    float caretX = contentOriginX + MeasurePrefixWithTabs(canvas, composedLine, visualCol, baseStyle);
                                    DrawCaret(canvas, caretX, y, lineHeight, theme.AccentColor);
                                }

                                continue;
                            }

                            // Built-in Find & Replace match highlights (translucent yellow + vivid orange active match)
                            if (drawFindHighlights && sliceText.Length > 0)
                            {
                                DrawFindMatchHighlights(
                                    canvas,
                                    vis,
                                    sliceText,
                                    contentOriginX,
                                    y,
                                    lineHeight,
                                    baseStyle,
                                    findMatchFill,
                                    findMatchBorder,
                                    activeFindFill,
                                    activeFindBorder);
                            }

                            // Legacy HighlightQuery amber highlights
                            if (drawLegacyQuery && sliceText.Length > 0)
                            {
                                DrawQueryHighlights(canvas, sliceText, _highlightQuery!, contentOriginX, y, lineHeight, baseStyle, queryFill, queryBorder);
                            }

                            // Selection highlight
                            if (!hasComposition && !_selection.IsEmpty)
                            {
                                DrawLineSelection(canvas, vis, logicalRec, sliceText, contentOriginX, y, lineHeight, baseStyle, selectionFill);
                            }

                            // Matching bracket highlights
                            if (hasBracketMatch && sliceText.Length > 0)
                            {
                                if (bracketA >= vis.Start && bracketA < vis.End)
                                    DrawBracketHighlight(canvas, sliceText, bracketA - vis.Start, contentOriginX, y, lineHeight, baseStyle, bracketFill, bracketStroke);
                                if (bracketB >= vis.Start && bracketB < vis.End)
                                    DrawBracketHighlight(canvas, sliceText, bracketB - vis.Start, contentOriginX, y, lineHeight, baseStyle, bracketFill, bracketStroke);
                            }

                            // Syntax-highlighted tokens (with true \t tab-stop expansion and preserved ligatures)
                            if (sliceText.Length > 0)
                            {
                                DrawSyntaxTokensForVisualLine(canvas, vis, logicalRec, sliceText, contentOriginX, y, lineHeight, baseStyle, theme);
                            }

                            // Active caret
                            if (showCodeCaret && _selection.IsEmpty && visIdx == activeCaretVisLine)
                            {
                                int col = MathHelper.Clamp(_caretIndex - vis.Start, 0, sliceText.Length);
                                float caretX = contentOriginX + MeasurePrefixWithTabs(canvas, sliceText, col, baseStyle);
                                DrawCaret(canvas, caretX, y, lineHeight, theme.AccentColor);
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

            // 4. Built-in macOS frosted Find / Replace overlay bar at top-right
            if (_isFindBarOpen)
            {
                DrawFindReplaceOverlayBar(canvas, theme);
            }
        }
        finally
        {
            canvas.Restore();
        }

        // 5. Inset focus ring halo drawn inside Bounds so ClipToBounds never clips it away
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

    private void DrawSyntaxTokensForVisualLine(
        IMacCanvas canvas,
        VisualLineRecord vis,
        LineRecord logicalRec,
        string sliceText,
        float contentOriginX,
        float y,
        float lineHeight,
        MacTextStyle baseStyle,
        MacTheme theme)
    {
        if (vis.Start == logicalRec.Start && vis.Length == logicalRec.Length)
        {
            IReadOnlyList<MacCodeToken> tokens = GetOrTokenizeLine(vis.LogicalLineIndex, logicalRec, sliceText);
            DrawTokenList(canvas, sliceText, tokens, contentOriginX, y, lineHeight, baseStyle, theme);
            return;
        }

        string fullLine = _text.Substring(logicalRec.Start, logicalRec.Length);
        IReadOnlyList<MacCodeToken> fullTokens = GetOrTokenizeLine(vis.LogicalLineIndex, logicalRec, fullLine);
        int sliceOffset = vis.Start - logicalRec.Start;
        int sliceEnd = sliceOffset + vis.Length;
        DrawTokenSlice(canvas, sliceText, fullTokens, sliceOffset, sliceEnd, contentOriginX, y, lineHeight, baseStyle, theme);
    }

    private void DrawTokenList(
        IMacCanvas canvas,
        string lineText,
        IReadOnlyList<MacCodeToken> tokens,
        float contentOriginX,
        float y,
        float lineHeight,
        MacTextStyle baseStyle,
        MacTheme theme)
    {
        float cursorX = contentOriginX;
        int col = 0;

        for (int t = 0; t < tokens.Count; t++)
        {
            MacCodeToken tok = tokens[t];
            if (tok.Length <= 0 || tok.Start >= lineText.Length)
                continue;

            int safeLen = Math.Min(tok.Length, lineText.Length - tok.Start);
            string seg = lineText.Substring(tok.Start, safeLen);
            string displaySeg = ExpandTabsSegment(seg, ref col);
            float segW = MeasureSegment(canvas, displaySeg, baseStyle);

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

                canvas.DrawText(displaySeg, new MacRect(cursorX, y, Math.Max(segW + 4f, 8f), lineHeight), tokenStyle);
            }

            cursorX += segW;
        }
    }

    private void DrawTokenSlice(
        IMacCanvas canvas,
        string sliceText,
        IReadOnlyList<MacCodeToken> fullTokens,
        int sliceOffset,
        int sliceEnd,
        float contentOriginX,
        float y,
        float lineHeight,
        MacTextStyle baseStyle,
        MacTheme theme)
    {
        float cursorX = contentOriginX;
        int col = 0;

        for (int t = 0; t < fullTokens.Count; t++)
        {
            MacCodeToken tok = fullTokens[t];
            if (tok.Length <= 0 || tok.End <= sliceOffset)
                continue;
            if (tok.Start >= sliceEnd)
                break;

            int segStartInLogical = Math.Max(tok.Start, sliceOffset);
            int segEndInLogical = Math.Min(tok.End, sliceEnd);
            int localStart = segStartInLogical - sliceOffset;
            int localLen = segEndInLogical - segStartInLogical;
            if (localLen <= 0 || localStart >= sliceText.Length)
                continue;

            int safeLen = Math.Min(localLen, sliceText.Length - localStart);
            string seg = sliceText.Substring(localStart, safeLen);
            string displaySeg = ExpandTabsSegment(seg, ref col);
            float segW = MeasureSegment(canvas, displaySeg, baseStyle);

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

                canvas.DrawText(displaySeg, new MacRect(cursorX, y, Math.Max(segW + 4f, 8f), lineHeight), tokenStyle);
            }

            cursorX += segW;
        }
    }

    private void DrawFindMatchHighlights(
        IMacCanvas canvas,
        VisualLineRecord vis,
        string sliceText,
        float contentOriginX,
        float y,
        float lineHeight,
        MacTextStyle baseStyle,
        MacColor matchFill,
        MacColor matchBorder,
        MacColor activeFill,
        MacColor activeBorder)
    {
        int mIdx = FindFirstMatchIndexOverlapping(vis.Start);
        while (mIdx < _findMatches.Count)
        {
            FindMatchSpan match = _findMatches[mIdx];
            if (match.Start >= vis.End)
                break;

            int segStart = MathHelper.Clamp(Math.Max(match.Start, vis.Start) - vis.Start, 0, sliceText.Length);
            int segEnd = MathHelper.Clamp(Math.Min(match.End, vis.End) - vis.Start, segStart, sliceText.Length);
            if (segEnd > segStart)
            {
                float x0 = contentOriginX + MeasurePrefixWithTabs(canvas, sliceText, segStart, baseStyle);
                float x1 = contentOriginX + MeasurePrefixWithTabs(canvas, sliceText, segEnd, baseStyle);
                bool isActive = mIdx == _activeFindMatchIndex;
                MacRect matchRect = new(x0 - 1f, y + 1.5f, Math.Max(4f, x1 - x0 + 2f), Math.Max(4f, lineHeight - 3f));
                canvas.DrawRoundRect(
                    matchRect,
                    new MacCornerRadius(3f),
                    new MacSolidBrush(isActive ? activeFill : matchFill),
                    stroke: isActive ? activeBorder : matchBorder,
                    strokeWidth: isActive ? 1.25f : 0.75f,
                    squircle: false);
            }

            mIdx++;
        }
    }

    private void DrawQueryHighlights(
        IMacCanvas canvas,
        string lineText,
        string query,
        float contentOriginX,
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

            float x0 = contentOriginX + MeasurePrefixWithTabs(canvas, lineText, found, baseStyle);
            float x1 = contentOriginX + MeasurePrefixWithTabs(canvas, lineText, found + query.Length, baseStyle);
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
        VisualLineRecord vis,
        LineRecord logicalRec,
        string sliceText,
        float contentOriginX,
        float y,
        float lineHeight,
        MacTextStyle baseStyle,
        MacColor selectionFill)
    {
        int lineSelStart = Math.Max(_selection.Start, vis.Start);
        int lineSelEnd = Math.Min(_selection.End, vis.End);
        bool isLastOfLogical = vis.End == logicalRec.End;
        bool includesLineBreak = isLastOfLogical &&
                                 _selection.Start <= logicalRec.End &&
                                 _selection.End > logicalRec.End &&
                                 logicalRec.End < _text.Length &&
                                 _text[logicalRec.End] == '\n';

        if (lineSelEnd <= lineSelStart && !includesLineBreak)
            return;

        int relStart = MathHelper.Clamp(lineSelStart - vis.Start, 0, sliceText.Length);
        int relEnd = MathHelper.Clamp(lineSelEnd - vis.Start, 0, sliceText.Length);
        float x0 = MeasurePrefixWithTabs(canvas, sliceText, relStart, baseStyle);
        float x1 = MeasurePrefixWithTabs(canvas, sliceText, relEnd, baseStyle);
        if (includesLineBreak)
            x1 += _fontSize * 0.55f;

        MacRect selRect = new(
            contentOriginX + x0,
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

        float x0 = originX + MeasurePrefixWithTabs(canvas, lineText, col, baseStyle);
        float x1 = originX + MeasurePrefixWithTabs(canvas, lineText, col + 1, baseStyle);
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

    private void UnindentSelectionOrCurrentLine()
    {
        if (_lines.Count == 0 || _text.Length == 0)
            return;

        int firstLine;
        int lastLine;
        if (_selection.IsEmpty)
        {
            firstLine = FindLineForIndex(_caretIndex);
            lastLine = firstLine;
        }
        else
        {
            firstLine = FindLineForIndex(_selection.Start);
            lastLine = FindLineForIndex(_selection.End);
            if (lastLine > firstLine && _selection.End == _lines[lastLine].Start)
                lastLine--;
        }

        int anchorShift = 0;
        int caretShift = 0;
        int totalRemoved = 0;
        int origAnchor = _selection.Anchor;
        int origCaret = _selection.Caret;

        var sb = new StringBuilder(_text.Length);
        int cursor = 0;

        for (int lineIdx = firstLine; lineIdx <= lastLine; lineIdx++)
        {
            LineRecord rec = _lines[lineIdx];
            int removeCount = ComputeUnindentLength(rec);
            if (removeCount <= 0)
                continue;

            if (rec.Start > cursor)
                sb.Append(_text, cursor, rec.Start - cursor);

            cursor = rec.Start + removeCount;
            totalRemoved += removeCount;

            anchorShift += ComputeDeletionIndexShift(origAnchor, rec.Start, removeCount);
            caretShift += ComputeDeletionIndexShift(origCaret, rec.Start, removeCount);
        }

        if (totalRemoved == 0)
            return;

        if (cursor < _text.Length)
            sb.Append(_text, cursor, _text.Length - cursor);

        string nextText = sb.ToString();
        int nextAnchor = MathHelper.Clamp(origAnchor + anchorShift, 0, nextText.Length);
        int nextCaret = MathHelper.Clamp(origCaret + caretShift, 0, nextText.Length);
        MacTextSelection nextSelection = _selection.IsEmpty
            ? MacTextSelection.CaretAt(nextCaret)
            : new MacTextSelection(nextAnchor, nextCaret);

        CommitEditWithSelection(nextText, nextSelection);
    }

    private int ComputeUnindentLength(LineRecord rec)
    {
        if (rec.Length <= 0 || rec.Start >= _text.Length)
            return 0;

        if (_text[rec.Start] == '\t')
            return 1;

        int spaces = 0;
        int maxSpaces = Math.Min(_tabSize, rec.Length);
        while (spaces < maxSpaces && _text[rec.Start + spaces] == ' ')
            spaces++;

        return spaces;
    }

    private static int ComputeDeletionIndexShift(int index, int delStart, int delLen)
    {
        if (index <= delStart)
            return 0;
        if (index >= delStart + delLen)
            return -delLen;
        return -(index - delStart);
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

    private int VisualLineCount => _wordWrap && _visualLines.Count > 0 ? _visualLines.Count : _lines.Count;

    private VisualLineRecord GetVisualLine(int visualLineIndex)
    {
        if (_wordWrap && _visualLines.Count > 0)
        {
            int clamped = MathHelper.Clamp(visualLineIndex, 0, _visualLines.Count - 1);
            return _visualLines[clamped];
        }

        int lineIdx = MathHelper.Clamp(visualLineIndex, 0, _lines.Count - 1);
        LineRecord rec = _lines[lineIdx];
        return new VisualLineRecord(lineIdx, rec.Start, rec.Length, IsFirstOfLogical: true);
    }

    private int FindVisualLineForIndex(int charIndex)
    {
        if (!_wordWrap || _visualLines.Count == 0)
            return FindLineForIndex(charIndex);

        int clamped = MathHelper.Clamp(charIndex, 0, _text.Length);
        int count = _visualLines.Count;
        int lo = 0;
        int hi = count - 1;

        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            VisualLineRecord vis = _visualLines[mid];
            bool hasWrappedContinuation = mid + 1 < count &&
                                          _visualLines[mid + 1].LogicalLineIndex == vis.LogicalLineIndex &&
                                          _visualLines[mid + 1].Start == vis.End;

            if (clamped < vis.Start)
            {
                hi = mid - 1;
            }
            else if (clamped > vis.End || (hasWrappedContinuation && clamped == vis.End))
            {
                lo = mid + 1;
            }
            else
            {
                return mid;
            }
        }

        return MathHelper.Clamp(lo, 0, count - 1);
    }

    private void InvalidateLayoutCaches()
    {
        _maxLineWidthDirty = true;
        InvalidateWrappedLinesCache();
    }

    private void InvalidateWrappedLinesCache()
    {
        _wrappedTextVersion = -1;
        _wrappedViewportWidth = float.NaN;
    }

    private void EnsureVisualLinesBuilt(float viewportWidth)
    {
        if (!_wordWrap)
            return;

        float safeWidth = float.IsNaN(viewportWidth) || float.IsInfinity(viewportWidth)
            ? GetViewportWidthFallback(GetGutterWidth())
            : Math.Max(24f, viewportWidth);
        string fontFamily = ResolveFontFamily();
        IMacTextMeasurer? measurer = MacTextMetrics.CustomMeasurer;

        if (_wrappedTextVersion == _textVersion &&
            !float.IsNaN(_wrappedViewportWidth) &&
            Math.Abs(_wrappedViewportWidth - safeWidth) < 0.5f &&
            MathHelper.Approximately(_wrappedFontSize, _fontSize) &&
            string.Equals(_wrappedFontFamily, fontFamily, StringComparison.Ordinal) &&
            _wrappedTabSize == _tabSize &&
            _wrappedLigatures == _enableLigatures &&
            ReferenceEquals(_wrappedMeasurer, measurer) &&
            _visualLines.Count > 0)
        {
            return;
        }

        _visualLines.Clear();
        MacTheme theme = EffectiveTheme;
        MacTextStyle style = BuildCodeTextStyle(theme, theme.LabelColor);

        for (int lineIdx = 0; lineIdx < _lines.Count; lineIdx++)
        {
            LineRecord rec = _lines[lineIdx];
            if (rec.Length == 0)
            {
                _visualLines.Add(new VisualLineRecord(lineIdx, rec.Start, 0, IsFirstOfLogical: true));
                continue;
            }

            string lineText = _text.Substring(rec.Start, rec.Length);
            if (MeasureLineWidthWithTabs(lineText, style) <= safeWidth)
            {
                _visualLines.Add(new VisualLineRecord(lineIdx, rec.Start, rec.Length, IsFirstOfLogical: true));
                continue;
            }

            WrapLogicalLine(lineIdx, rec.Start, lineText, safeWidth, style, _visualLines);
        }

        if (_visualLines.Count == 0)
            _visualLines.Add(new VisualLineRecord(0, 0, 0, IsFirstOfLogical: true));

        _wrappedTextVersion = _textVersion;
        _wrappedViewportWidth = safeWidth;
        _wrappedFontSize = _fontSize;
        _wrappedFontFamily = fontFamily;
        _wrappedTabSize = _tabSize;
        _wrappedLigatures = _enableLigatures;
        _wrappedMeasurer = measurer;
    }

    private void WrapLogicalLine(
        int logicalLineIndex,
        int logicalStart,
        string lineText,
        float maxWidth,
        MacTextStyle style,
        List<VisualLineRecord> output)
    {
        int cursor = 0;
        int len = lineText.Length;
        bool isFirst = true;

        while (cursor < len)
        {
            string remaining = cursor == 0 ? lineText : lineText.Substring(cursor);
            if (MeasureLineWidthWithTabs(remaining, style) <= maxWidth)
            {
                output.Add(new VisualLineRecord(logicalLineIndex, logicalStart + cursor, len - cursor, isFirst));
                break;
            }

            int firstEnd = MacGraphemeCluster.GetNextClusterEnd(lineText, cursor);
            if (firstEnd <= cursor)
                firstEnd = Math.Min(len, cursor + 1);

            int splitAt;
            if (firstEnd >= len || MeasureLineWidthWithTabs(lineText.Substring(cursor, firstEnd - cursor), style) > maxWidth)
            {
                splitAt = firstEnd;
            }
            else
            {
                int lo = firstEnd;
                int hi = len;

                while (lo < hi)
                {
                    int mid = lo + ((hi - lo + 1) >> 1);
                    if (mid < len)
                    {
                        int prevStart = MacGraphemeCluster.GetPreviousClusterStart(lineText, mid);
                        int prevEnd = MacGraphemeCluster.GetNextClusterEnd(lineText, prevStart);
                        if (prevEnd > mid)
                            mid = prevStart;
                    }

                    if (mid <= lo)
                    {
                        mid = MacGraphemeCluster.GetNextClusterEnd(lineText, lo);
                        if (mid <= lo || mid > hi)
                            break;
                    }

                    if (MeasureLineWidthWithTabs(lineText.Substring(cursor, mid - cursor), style) <= maxWidth)
                    {
                        lo = mid;
                    }
                    else
                    {
                        int shrunk = MacGraphemeCluster.GetPreviousClusterStart(lineText, mid);
                        hi = shrunk < mid ? Math.Max(lo, shrunk) : Math.Max(lo, mid - 1);
                    }
                }

                int fitEnd = lo;
                int breakPos = FindCodeWrapBreakPosition(lineText, cursor, fitEnd);
                splitAt = breakPos > cursor ? breakPos : fitEnd;
            }

            output.Add(new VisualLineRecord(logicalLineIndex, logicalStart + cursor, splitAt - cursor, isFirst));
            cursor = splitAt;
            isFirst = false;
        }
    }

    private static int FindCodeWrapBreakPosition(string lineText, int start, int fitEnd)
    {
        // Prefer breaking immediately after horizontal whitespace
        for (int k = fitEnd; k > start; k--)
        {
            char prev = lineText[k - 1];
            if (prev == ' ' || prev == '\t')
                return k;
        }

        // Secondary preference: break after common code punctuation delimiters
        for (int k = fitEnd; k > start; k--)
        {
            char prev = lineText[k - 1];
            if (prev == ',' || prev == ';' || prev == '/' || prev == '\\' || prev == '.' ||
                prev == '-' || prev == '(' || prev == ')' || prev == '[' || prev == ']' ||
                prev == '{' || prev == '}')
            {
                return k;
            }
        }

        return fitEnd;
    }

    private float GetMaxLinePixelWidth()
    {
        if (_wordWrap)
            return 0f;

        string fontFamily = ResolveFontFamily();
        IMacTextMeasurer? measurer = MacTextMetrics.CustomMeasurer;

        if (!_maxLineWidthDirty &&
            MathHelper.Approximately(_cachedMaxLineFontSize, _fontSize) &&
            string.Equals(_cachedMaxLineFontFamily, fontFamily, StringComparison.Ordinal) &&
            _cachedMaxLineTabSize == _tabSize &&
            _cachedMaxLineLigatures == _enableLigatures &&
            ReferenceEquals(_cachedMaxLineMeasurer, measurer))
        {
            return _cachedMaxLineWidth;
        }

        MacTheme theme = EffectiveTheme;
        MacTextStyle style = BuildCodeTextStyle(theme, theme.LabelColor);
        float maxW = 0f;

        if (_lines.Count <= 256)
        {
            for (int i = 0; i < _lines.Count; i++)
            {
                LineRecord rec = _lines[i];
                if (rec.Length == 0)
                    continue;

                string lineText = _text.Substring(rec.Start, rec.Length);
                float w = MeasureLineWidthWithTabs(lineText, style);
                if (w > maxW)
                    maxW = w;
            }
        }
        else
        {
            // Fast O(N) weighted column scan for 10,000+ line documents: measure top candidate lines exactly
            int maxWeightedCols = 0;
            var candidates = new List<int>(64);

            for (int i = 0; i < _lines.Count; i++)
            {
                LineRecord rec = _lines[i];
                if (rec.Length == 0)
                    continue;

                int cols = EstimateWeightedColumns(_text, rec.Start, rec.Length, _tabSize);
                if (cols > maxWeightedCols)
                {
                    maxWeightedCols = cols;
                    candidates.Clear();
                    candidates.Add(i);
                }
                else if (cols >= (maxWeightedCols * 4) / 5 && candidates.Count < 64)
                {
                    candidates.Add(i);
                }
            }

            if (_caretLine >= 0 && _caretLine < _lines.Count && candidates.IndexOf(_caretLine) < 0)
                candidates.Add(_caretLine);

            for (int c = 0; c < candidates.Count; c++)
            {
                LineRecord rec = _lines[candidates[c]];
                if (rec.Length == 0)
                    continue;

                string lineText = _text.Substring(rec.Start, rec.Length);
                float w = MeasureLineWidthWithTabs(lineText, style);
                if (w > maxW)
                    maxW = w;
            }
        }

        _cachedMaxLineWidth = maxW > 0f ? maxW + HorizontalExtentTrailingPadding : 0f;
        _cachedMaxLineFontSize = _fontSize;
        _cachedMaxLineFontFamily = fontFamily;
        _cachedMaxLineTabSize = _tabSize;
        _cachedMaxLineLigatures = _enableLigatures;
        _cachedMaxLineMeasurer = measurer;
        _maxLineWidthDirty = false;
        return _cachedMaxLineWidth;
    }

    private static int EstimateWeightedColumns(string text, int start, int length, int tabSize)
    {
        int col = 0;
        int end = start + length;
        for (int i = start; i < end; i++)
        {
            char ch = text[i];
            if (ch == '\t')
            {
                col += tabSize - (col % tabSize);
            }
            else if (char.IsHighSurrogate(ch) && i + 1 < end && char.IsLowSurrogate(text[i + 1]))
            {
                col += 2;
                i++;
            }
            else if (ch >= 0x2E80)
            {
                col += 2;
            }
            else
            {
                col += 1;
            }
        }
        return col;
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
        if (_wordWrap)
        {
            EnsureVisualLinesBuilt(GetViewportWidthFallback(GetGutterWidth()));
            int currentVis = FindVisualLineForIndex(_caretIndex);
            VisualLineRecord currentRec = GetVisualLine(currentVis);
            if (_preferredColumn < 0)
                _preferredColumn = Math.Max(0, _caretIndex - currentRec.Start);

            int targetVis = MathHelper.Clamp(currentVis + lineDelta, 0, VisualLineCount - 1);
            int targetIndex;
            if (targetVis == currentVis && lineDelta < 0)
            {
                targetIndex = 0;
            }
            else if (targetVis == currentVis && lineDelta > 0)
            {
                targetIndex = _text.Length;
            }
            else
            {
                VisualLineRecord targetRec = GetVisualLine(targetVis);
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
            return;
        }

        if (_preferredColumn < 0)
            _preferredColumn = _caretColumn;

        int targetLine = MathHelper.Clamp(_caretLine + lineDelta, 0, _lines.Count - 1);
        int targetIdx;
        if (targetLine == _caretLine && lineDelta < 0)
        {
            targetIdx = 0;
        }
        else if (targetLine == _caretLine && lineDelta > 0)
        {
            targetIdx = _text.Length;
        }
        else
        {
            LineRecord targetRec = _lines[targetLine];
            int targetCol = Math.Min(_preferredColumn, targetRec.Length);
            targetIdx = targetRec.Start + targetCol;
            if (targetIdx > targetRec.Start && targetIdx < targetRec.End)
            {
                int prevStart = MacGraphemeCluster.GetPreviousClusterStart(_text, targetIdx);
                int prevEnd = MacGraphemeCluster.GetNextClusterEnd(_text, prevStart);
                if (prevEnd > targetIdx)
                    targetIdx = prevStart;
            }
        }

        MoveCaretTo(targetIdx, extend);
    }

    private int HitTestCharacterIndex(MacPoint point)
    {
        float lineHeight = ResolveLineHeight();
        float gutterW = GetGutterWidth();
        MacRect viewport = GetCodeViewportRect(gutterW);
        if (_wordWrap)
            EnsureVisualLinesBuilt(viewport.Width);

        float relY = point.Y - viewport.Y + _scrollOffsetY;
        int visIdx = MathHelper.Clamp((int)Math.Floor(relY / lineHeight), 0, VisualLineCount - 1);
        VisualLineRecord vis = GetVisualLine(visIdx);
        if (vis.Length == 0)
            return vis.Start;

        string lineText = _text.Substring(vis.Start, vis.Length);
        float localX = point.X - viewport.X + (_wordWrap ? 0f : _scrollOffsetX);
        MacTextStyle style = BuildCodeTextStyle(EffectiveTheme, EffectiveTheme.LabelColor);
        int col = HitTestLineWithTabs(lineText, localX, style);
        return vis.Start + col;
    }

    private void CommitEdit(string nextText, int newCaret) =>
        CommitEditWithSelection(nextText, MacTextSelection.CaretAt(newCaret));

    private void CommitEditWithSelection(string nextText, MacTextSelection nextSelection)
    {
        ClearImeCompositionState();
        string normalized = MacInputHelpers.NormalizeLineEndings(nextText);
        if (string.Equals(_text, normalized, StringComparison.Ordinal))
        {
            Selection = nextSelection;
            return;
        }

        _undoStack.Push(new CodeSnapshot(_text, _caretIndex, _selection));
        _text = normalized;
        _textVersion++;
        InvalidateLayoutCaches();
        RebuildLineIndex();
        _selection = nextSelection.Clamp(_text.Length);
        _caretIndex = _selection.Caret;
        _preferredColumn = -1;
        UpdateCaretLineColumn(raiseEvent: true);
        RebuildFindMatches();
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
        _textVersion++;
        InvalidateLayoutCaches();
        RebuildLineIndex();
        _selection = snapshot.Selection.Clamp(_text.Length);
        _caretIndex = MathHelper.Clamp(snapshot.CaretIndex, 0, _text.Length);
        if (_selection.Caret != _caretIndex)
            _selection = MacTextSelection.CaretAt(_caretIndex);
        _preferredColumn = -1;
        UpdateCaretLineColumn(raiseEvent: true);
        RebuildFindMatches();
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
        float bottom = Bounds.Bottom - VerticalPadding - (!_wordWrap && _horizontalScrollBar.CanScroll ? 10f : 0f);
        return new MacRect(left, top, Math.Max(0f, right - left), Math.Max(0f, bottom - top));
    }

    private float GetViewportHeightFallback()
    {
        float horizontalReserve = (!_wordWrap && _horizontalScrollBar.CanScroll) ? 10f : 0f;
        if (!Bounds.IsEmpty)
            return Math.Max(ResolveLineHeight(), Bounds.Height - VerticalPadding * 2f - horizontalReserve);

        float fallbackH = Height ?? 240f;
        return Math.Max(ResolveLineHeight(), fallbackH - VerticalPadding * 2f - horizontalReserve);
    }

    private float GetViewportWidthFallback(float gutterWidth)
    {
        float verticalReserve = _scrollBar.CanScroll ? 8f : 0f;
        if (!Bounds.IsEmpty)
            return Math.Max(40f, Bounds.Width - gutterWidth - HorizontalPadding * 2f - verticalReserve);

        float fallbackW = Width ?? 460f;
        return Math.Max(40f, fallbackW - gutterWidth - HorizontalPadding * 2f - verticalReserve);
    }

    private int ComputeVisibleLineCount() =>
        Math.Max(1, (int)Math.Floor(GetViewportHeightFallback() / ResolveLineHeight()));

    private float ComputeMaxScrollOffsetY()
    {
        float lineHeight = ResolveLineHeight();
        if (_wordWrap)
            EnsureVisualLinesBuilt(GetViewportWidthFallback(GetGutterWidth()));

        float extent = Math.Max(lineHeight, VisualLineCount * lineHeight);
        return Math.Max(0f, extent - GetViewportHeightFallback());
    }

    private float ComputeMaxScrollOffsetX()
    {
        if (_wordWrap)
            return 0f;

        float viewportW = GetViewportWidthFallback(GetGutterWidth());
        float extentW = GetMaxLinePixelWidth();
        return Math.Max(0f, extentW - viewportW);
    }

    private void SyncScrollMetrics()
    {
        float lineHeight = ResolveLineHeight();
        float gutterW = GetGutterWidth();
        float rawW = !Bounds.IsEmpty ? Bounds.Width : (Width ?? 460f);
        float rawH = !Bounds.IsEmpty ? Bounds.Height : (Height ?? 240f);
        float baseViewportW = Math.Max(40f, rawW - gutterW - HorizontalPadding * 2f);
        float baseViewportH = Math.Max(lineHeight, rawH - VerticalPadding * 2f);

        float viewportW = baseViewportW;
        float viewportH = baseViewportH;
        float extentH;
        float extentW;

        if (_wordWrap)
        {
            EnsureVisualLinesBuilt(baseViewportW);
            extentH = Math.Max(lineHeight, VisualLineCount * lineHeight);
            if (extentH > baseViewportH + 0.5f)
            {
                viewportW = Math.Max(40f, baseViewportW - 8f);
                EnsureVisualLinesBuilt(viewportW);
                extentH = Math.Max(lineHeight, VisualLineCount * lineHeight);
            }

            extentW = viewportW;
            _scrollOffsetX = 0f;
        }
        else
        {
            float maxLineW = GetMaxLinePixelWidth();
            bool needsH = maxLineW > baseViewportW + 0.5f;
            viewportH = Math.Max(lineHeight, baseViewportH - (needsH ? 10f : 0f));
            extentH = Math.Max(lineHeight, _lines.Count * lineHeight);
            bool needsV = extentH > viewportH + 0.5f;
            viewportW = Math.Max(40f, baseViewportW - (needsV ? 8f : 0f));
            needsH = maxLineW > viewportW + 0.5f;
            viewportH = Math.Max(lineHeight, baseViewportH - (needsH ? 10f : 0f));
            extentW = Math.Max(viewportW, maxLineW);
        }

        float maxScrollY = Math.Max(0f, extentH - viewportH);
        float clampedY = MathHelper.Clamp(_scrollOffsetY, 0f, maxScrollY);
        _scrollOffsetY = clampedY;

        float maxScrollX = _wordWrap ? 0f : Math.Max(0f, extentW - viewportW);
        float clampedX = _wordWrap ? 0f : MathHelper.Clamp(_scrollOffsetX, 0f, maxScrollX);
        _scrollOffsetX = clampedX;

        _syncingScrollBar = true;
        try
        {
            _scrollBar.ViewportSize = viewportH;
            _scrollBar.ExtentSize = extentH;
            _scrollBar.Offset = clampedY;
            _scrollBar.IsHitTestVisible = _scrollBar.CanScroll;
        }
        finally
        {
            _syncingScrollBar = false;
        }

        _syncingHorizontalScrollBar = true;
        try
        {
            if (_horizontalScrollBar.IsVisible != !_wordWrap)
                _horizontalScrollBar.IsVisible = !_wordWrap;
            _horizontalScrollBar.ViewportSize = viewportW;
            _horizontalScrollBar.ExtentSize = _wordWrap ? viewportW : extentW;
            _horizontalScrollBar.Offset = clampedX;
            _horizontalScrollBar.IsHitTestVisible = !_wordWrap && _horizontalScrollBar.CanScroll;
        }
        finally
        {
            _syncingHorizontalScrollBar = false;
        }

        if (!Bounds.IsEmpty)
            ArrangeScrollBars(Bounds);
    }

    private void ArrangeScrollBars(MacRect bounds)
    {
        float gutterW = GetGutterWidth();
        bool hVisible = !_wordWrap && _horizontalScrollBar.IsVisible && _horizontalScrollBar.CanScroll;
        bool vVisible = _scrollBar.IsVisible && _scrollBar.CanScroll;

        float sbH = Math.Max(0f, bounds.Height - 6f - (hVisible ? 10f : 0f));
        _scrollBar.Arrange(new MacRect(
            bounds.Right - 10f - ScrollBarInsetRight,
            bounds.Top + 3f,
            10f,
            sbH));

        float hLeft = bounds.Left + gutterW + 3f;
        float hRight = bounds.Right - 3f - (vVisible ? 12f : 0f);
        _horizontalScrollBar.Arrange(new MacRect(
            hLeft,
            bounds.Bottom - 10f - ScrollBarInsetBottom,
            Math.Max(0f, hRight - hLeft),
            10f));
    }

    private void EnsureCaretVisible() =>
        EnsureIndexVisible(_caretIndex);

    private void EnsureIndexVisible(int charIndex)
    {
        if (Bounds.IsEmpty && !Width.HasValue && !Height.HasValue)
            return;

        float lineHeight = ResolveLineHeight();
        float gutterW = GetGutterWidth();
        float viewportW = GetViewportWidthFallback(gutterW);
        float viewportH = GetViewportHeightFallback();
        if (viewportH <= 0f || viewportW <= 0f)
            return;

        if (_wordWrap)
            EnsureVisualLinesBuilt(viewportW);

        int clampedIndex = MathHelper.Clamp(charIndex, 0, _text.Length);
        int visLineIdx = FindVisualLineForIndex(clampedIndex);
        float lineTop = visLineIdx * lineHeight;
        float lineBottom = lineTop + lineHeight;

        if (lineTop < _scrollOffsetY)
            ScrollOffsetY = lineTop;
        else if (lineBottom > _scrollOffsetY + viewportH)
            ScrollOffsetY = lineBottom - viewportH;

        if (!_wordWrap)
        {
            VisualLineRecord vis = GetVisualLine(visLineIdx);
            string lineText = vis.Length > 0 ? _text.Substring(vis.Start, vis.Length) : string.Empty;
            int col = MathHelper.Clamp(clampedIndex - vis.Start, 0, lineText.Length);
            MacTheme theme = EffectiveTheme;
            MacTextStyle baseStyle = BuildCodeTextStyle(theme, theme.LabelColor);
            float caretX = MeasurePrefixWithTabs(lineText, col, baseStyle);

            float hMargin = Math.Min(24f, viewportW * 0.2f);
            if (caretX <= 0.5f)
            {
                if (_scrollOffsetX > 0f)
                    ScrollOffsetX = 0f;
            }
            else if (caretX < _scrollOffsetX + Math.Min(hMargin, caretX))
            {
                ScrollOffsetX = Math.Max(0f, caretX - hMargin);
            }
            else if (caretX > _scrollOffsetX + viewportW - 4f)
            {
                ScrollOffsetX = caretX - viewportW + hMargin;
            }
        }
    }

    private void OnScrollBarOffsetChanged(float offset)
    {
        if (_syncingScrollBar)
            return;

        _scrollOffsetY = MathHelper.Clamp(offset, 0f, ComputeMaxScrollOffsetY());
        InvalidateVisual();
    }

    private void OnHorizontalScrollBarOffsetChanged(float offset)
    {
        if (_syncingHorizontalScrollBar || _wordWrap)
            return;

        _scrollOffsetX = MathHelper.Clamp(offset, 0f, ComputeMaxScrollOffsetX());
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

    // -------------------------------------------------------------------------
    // True \t Tab-Stop Expansion, Measurement & Hit-Testing
    // -------------------------------------------------------------------------

    private string ExpandTabs(string text)
    {
        int col = 0;
        return ExpandTabsSegment(text, ref col);
    }

    private string ExpandTabsSegment(string text, ref int column)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        int firstTab = text.IndexOf('\t');
        if (firstTab < 0)
        {
            column = AdvanceVisualColumn(text, 0, text.Length, column);
            return text;
        }

        var sb = new StringBuilder(text.Length + _tabSize * 2);
        int len = text.Length;
        for (int i = 0; i < len; i++)
        {
            char ch = text[i];
            if (ch == '\t')
            {
                int spaces = _tabSize - (column % _tabSize);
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

    private float MeasureLineWidthWithTabs(string lineText, MacTextStyle baseStyle)
    {
        if (string.IsNullOrEmpty(lineText))
            return 0f;

        string expanded = ExpandTabs(lineText);
        return Math.Max(0f, MacTextMetrics.MeasureSingleLineWidth(expanded, baseStyle));
    }

    private float MeasurePrefixWithTabs(string line, int charCount, MacTextStyle baseStyle)
    {
        if (string.IsNullOrEmpty(line) || charCount <= 0)
            return 0f;

        int safe = Math.Min(charCount, line.Length);
        string prefix = safe == line.Length ? line : line.Substring(0, safe);
        string expanded = ExpandTabs(prefix);
        return Math.Max(0f, MacTextMetrics.MeasureSingleLineWidth(expanded, baseStyle));
    }

    private float MeasurePrefixWithTabs(IMacCanvas canvas, string line, int charCount, MacTextStyle baseStyle)
    {
        if (string.IsNullOrEmpty(line) || charCount <= 0)
            return 0f;

        int safe = Math.Min(charCount, line.Length);
        string prefix = safe == line.Length ? line : line.Substring(0, safe);
        string expanded = ExpandTabs(prefix);
        return MeasureSegment(canvas, expanded, baseStyle);
    }

    private int HitTestLineWithTabs(string lineText, float localX, MacTextStyle baseStyle)
    {
        if (string.IsNullOrEmpty(lineText) || localX <= 0f)
            return 0;

        if (lineText.IndexOf('\t') < 0)
            return MacTextMetrics.HitTestCaretIndex(lineText, localX, baseStyle);

        string expanded = ExpandTabs(lineText);
        int visIdx = MacTextMetrics.HitTestCaretIndex(expanded, localX, baseStyle);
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
                int spaces = _tabSize - (col % _tabSize);
                int nextVis = visPos + spaces;
                if (visIdx <= visPos)
                    return i;
                if (visIdx < nextVis)
                {
                    float x0 = visPos > 0 ? MacTextMetrics.MeasureSingleLineWidth(expanded.Substring(0, visPos), baseStyle) : 0f;
                    float x1 = MacTextMetrics.MeasureSingleLineWidth(expanded.Substring(0, nextVis), baseStyle);
                    return localX < (x0 + x1) * 0.5f ? i : i + 1;
                }

                visPos = nextVis;
                col += spaces;
            }
            else if (char.IsHighSurrogate(ch) && i + 1 < len && char.IsLowSurrogate(lineText[i + 1]))
            {
                int nextVis = visPos + 2;
                if (visIdx <= visPos)
                    return i;
                if (visIdx < nextVis)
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

    // -------------------------------------------------------------------------
    // Built-In Find & Replace Engine & macOS Frosted Overlay Bar
    // -------------------------------------------------------------------------

    private static string SanitizeFindReplaceQuery(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        string source = value!;
        if (source.IndexOf('\r') < 0 && source.IndexOf('\n') < 0)
            return source;

        return source.Replace("\r", string.Empty).Replace("\n", string.Empty);
    }

    private void ApplyInitialFindQuery(string? initialQuery, bool preserveExistingWhenAlreadyOpen = false)
    {
        if (initialQuery != null)
        {
            _findQuery = SanitizeFindReplaceQuery(initialQuery);
            _findQuerySelectAll = false;
            return;
        }

        if (preserveExistingWhenAlreadyOpen && _findQuery.Length > 0)
            return;

        if (!_selection.IsEmpty)
        {
            string selected = SelectedText;
            if (selected.Length > 0 && selected.IndexOf('\n') < 0 && selected.IndexOf('\r') < 0)
            {
                _findQuery = selected;
                _findQuerySelectAll = false;
            }
        }
    }

    private void RebuildFindMatches()
    {
        _findMatches.Clear();

        if (_findQuery.Length == 0 || _text.Length == 0 || _findQuery.Length > _text.Length)
        {
            _activeFindMatchIndex = -1;
            return;
        }

        StringComparison comparison = _findMatchCase
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;

        int idx = 0;
        int maxStart = _text.Length - _findQuery.Length;
        while (idx <= maxStart)
        {
            int found = _text.IndexOf(_findQuery, idx, comparison);
            if (found < 0)
                break;

            if (!_findWholeWord || IsWholeWordMatch(_text, found, _findQuery.Length))
            {
                _findMatches.Add(new FindMatchSpan(found, _findQuery.Length));
                idx = found + _findQuery.Length;
            }
            else
            {
                idx = found + 1;
            }
        }

        _activeFindMatchIndex = _findMatches.Count == 0
            ? -1
            : FindFirstMatchIndexAtOrAfter(_selection.Start);
    }

    private static bool IsWholeWordMatch(string text, int start, int length)
    {
        bool leftOk = start <= 0 || !IsFindWordChar(text[start - 1]);
        int end = start + length;
        bool rightOk = end >= text.Length || !IsFindWordChar(text[end]);
        return leftOk && rightOk;
    }

    private static bool IsFindWordChar(char c) => c == '_' || char.IsLetterOrDigit(c);

    private int FindFirstMatchIndexAtOrAfter(int charIndex)
    {
        int count = _findMatches.Count;
        if (count == 0)
            return -1;

        int lo = 0;
        int hi = count - 1;
        int result = 0;

        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (_findMatches[mid].Start >= charIndex)
            {
                result = mid;
                hi = mid - 1;
            }
            else
            {
                lo = mid + 1;
            }
        }

        return result;
    }

    private int FindLastMatchIndexBefore(int charIndex)
    {
        int count = _findMatches.Count;
        if (count == 0)
            return -1;

        int lo = 0;
        int hi = count - 1;
        int result = count - 1;

        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (_findMatches[mid].Start < charIndex)
            {
                result = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return result;
    }

    private int FindFirstMatchIndexOverlapping(int rangeStart)
    {
        int count = _findMatches.Count;
        int lo = 0;
        int hi = count;

        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (_findMatches[mid].End <= rangeStart)
                lo = mid + 1;
            else
                hi = mid;
        }

        return lo;
    }

    private void SelectFindMatch(int matchIndex)
    {
        if (matchIndex < 0 || matchIndex >= _findMatches.Count)
            return;

        FindMatchSpan match = _findMatches[matchIndex];
        _selection = new MacTextSelection(match.Start, match.End);
        _caretIndex = match.End;
        _preferredColumn = -1;
        UpdateCaretLineColumn(raiseEvent: true);
        EnsureIndexVisible(match.Start);
        EnsureIndexVisible(match.End);
        ResetCaretBlink();
    }

    private void HandleFindBarTextInput(string text)
    {
        string sanitized = SanitizeFindReplaceQuery(text);
        if (sanitized.Length == 0)
            return;

        if (_findBarFocusField == FindBarFocusField.Find)
        {
            if (_findQuerySelectAll)
            {
                _findQuery = sanitized;
                _findQueryCaret = _findQuery.Length;
                _findQuerySelectAll = false;
            }
            else
            {
                int pos = MathHelper.Clamp(_findQueryCaret, 0, _findQuery.Length);
                _findQuery = _findQuery.Insert(pos, sanitized);
                _findQueryCaret = pos + sanitized.Length;
            }

            RebuildFindMatches();
            if (_activeFindMatchIndex >= 0 && _activeFindMatchIndex < _findMatches.Count)
                SelectFindMatch(_activeFindMatchIndex);
            ResetCaretBlink();
            InvalidateVisual();
        }
        else if (_findBarFocusField == FindBarFocusField.Replace && !_isReadOnly)
        {
            if (_replaceQuerySelectAll)
            {
                _replaceQuery = sanitized;
                _replaceQueryCaret = _replaceQuery.Length;
                _replaceQuerySelectAll = false;
            }
            else
            {
                int pos = MathHelper.Clamp(_replaceQueryCaret, 0, _replaceQuery.Length);
                _replaceQuery = _replaceQuery.Insert(pos, sanitized);
                _replaceQueryCaret = pos + sanitized.Length;
            }

            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    private bool HandleFindBarKeyDown(MacKeyEventArgs e, bool primary, bool shift)
    {
        bool isFindField = _findBarFocusField == FindBarFocusField.Find;
        bool isReplaceField = _findBarFocusField == FindBarFocusField.Replace;
        if (!isFindField && !isReplaceField)
            return false;

        // Let Undo/Redo pass through to the editor so Replace/ReplaceAll can be undone immediately
        if (primary && (e.Key == MacKey.Z || e.Key == MacKey.Y))
            return false;

        if (primary)
        {
            switch (e.Key)
            {
                case MacKey.A:
                    if (isFindField)
                    {
                        _findQuerySelectAll = _findQuery.Length > 0;
                        _findQueryCaret = _findQuery.Length;
                    }
                    else
                    {
                        _replaceQuerySelectAll = _replaceQuery.Length > 0;
                        _replaceQueryCaret = _replaceQuery.Length;
                    }
                    InvalidateVisual();
                    e.Handled = true;
                    return true;

                case MacKey.C:
                {
                    string src = isFindField ? _findQuery : _replaceQuery;
                    if (src.Length > 0)
                        ResolveClipboard().SetText(src);
                    e.Handled = true;
                    return true;
                }

                case MacKey.X:
                {
                    string src = isFindField ? _findQuery : _replaceQuery;
                    if (src.Length > 0)
                        ResolveClipboard().SetText(src);
                    if (isFindField)
                    {
                        _findQuery = string.Empty;
                        _findQueryCaret = 0;
                        _findQuerySelectAll = false;
                        RebuildFindMatches();
                    }
                    else if (!_isReadOnly)
                    {
                        _replaceQuery = string.Empty;
                        _replaceQueryCaret = 0;
                        _replaceQuerySelectAll = false;
                    }
                    InvalidateVisual();
                    e.Handled = true;
                    return true;
                }

                case MacKey.V:
                {
                    string? clip = ResolveClipboard().GetText();
                    if (!string.IsNullOrEmpty(clip))
                        HandleFindBarTextInput(clip!);
                    e.Handled = true;
                    return true;
                }

                case MacKey.Enter:
                    if (isReplaceField && !_isReadOnly)
                        ReplaceAll();
                    else
                        FindNext();
                    e.Handled = true;
                    return true;
            }
        }

        switch (e.Key)
        {
            case MacKey.Enter:
                if (isFindField)
                {
                    if (shift) FindPrevious();
                    else FindNext();
                }
                else if (!_isReadOnly)
                {
                    ReplaceCurrent();
                }
                e.Handled = true;
                return true;

            case MacKey.Tab:
                if (_isReplaceMode && !_isReadOnly)
                {
                    _findBarFocusField = isFindField ? FindBarFocusField.Replace : FindBarFocusField.Find;
                    _findQuerySelectAll = false;
                    _replaceQuerySelectAll = false;
                }
                else
                {
                    _findBarFocusField = FindBarFocusField.None;
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                return true;

            case MacKey.Backspace:
                EditActiveFindBarQuery(deleteBackward: true);
                e.Handled = true;
                return true;

            case MacKey.Delete:
                EditActiveFindBarQuery(deleteBackward: false);
                e.Handled = true;
                return true;

            case MacKey.Left:
                if (isFindField)
                {
                    _findQuerySelectAll = false;
                    _findQueryCaret = MacGraphemeCluster.GetPreviousClusterStart(_findQuery, MathHelper.Clamp(_findQueryCaret, 0, _findQuery.Length));
                }
                else
                {
                    _replaceQuerySelectAll = false;
                    _replaceQueryCaret = MacGraphemeCluster.GetPreviousClusterStart(_replaceQuery, MathHelper.Clamp(_replaceQueryCaret, 0, _replaceQuery.Length));
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                return true;

            case MacKey.Right:
                if (isFindField)
                {
                    _findQuerySelectAll = false;
                    _findQueryCaret = MacGraphemeCluster.GetNextClusterEnd(_findQuery, MathHelper.Clamp(_findQueryCaret, 0, _findQuery.Length));
                }
                else
                {
                    _replaceQuerySelectAll = false;
                    _replaceQueryCaret = MacGraphemeCluster.GetNextClusterEnd(_replaceQuery, MathHelper.Clamp(_replaceQueryCaret, 0, _replaceQuery.Length));
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                return true;

            case MacKey.Home:
                if (isFindField) { _findQueryCaret = 0; _findQuerySelectAll = false; }
                else { _replaceQueryCaret = 0; _replaceQuerySelectAll = false; }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                return true;

            case MacKey.End:
                if (isFindField) { _findQueryCaret = _findQuery.Length; _findQuerySelectAll = false; }
                else { _replaceQueryCaret = _replaceQuery.Length; _replaceQuerySelectAll = false; }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                return true;
        }

        return false;
    }

    private void EditActiveFindBarQuery(bool deleteBackward)
    {
        if (_findBarFocusField == FindBarFocusField.Find)
        {
            if (_findQuerySelectAll)
            {
                _findQuery = string.Empty;
                _findQueryCaret = 0;
                _findQuerySelectAll = false;
            }
            else if (deleteBackward)
            {
                int pos = MathHelper.Clamp(_findQueryCaret, 0, _findQuery.Length);
                if (pos > 0)
                {
                    int prev = MacGraphemeCluster.GetPreviousClusterStart(_findQuery, pos);
                    _findQuery = _findQuery.Remove(prev, pos - prev);
                    _findQueryCaret = prev;
                }
            }
            else
            {
                int pos = MathHelper.Clamp(_findQueryCaret, 0, _findQuery.Length);
                if (pos < _findQuery.Length)
                {
                    int next = MacGraphemeCluster.GetNextClusterEnd(_findQuery, pos);
                    _findQuery = _findQuery.Remove(pos, next - pos);
                }
            }

            RebuildFindMatches();
            if (_activeFindMatchIndex >= 0 && _activeFindMatchIndex < _findMatches.Count)
                SelectFindMatch(_activeFindMatchIndex);
            ResetCaretBlink();
            InvalidateVisual();
        }
        else if (_findBarFocusField == FindBarFocusField.Replace && !_isReadOnly)
        {
            if (_replaceQuerySelectAll)
            {
                _replaceQuery = string.Empty;
                _replaceQueryCaret = 0;
                _replaceQuerySelectAll = false;
            }
            else if (deleteBackward)
            {
                int pos = MathHelper.Clamp(_replaceQueryCaret, 0, _replaceQuery.Length);
                if (pos > 0)
                {
                    int prev = MacGraphemeCluster.GetPreviousClusterStart(_replaceQuery, pos);
                    _replaceQuery = _replaceQuery.Remove(prev, pos - prev);
                    _replaceQueryCaret = prev;
                }
            }
            else
            {
                int pos = MathHelper.Clamp(_replaceQueryCaret, 0, _replaceQuery.Length);
                if (pos < _replaceQuery.Length)
                {
                    int next = MacGraphemeCluster.GetNextClusterEnd(_replaceQuery, pos);
                    _replaceQuery = _replaceQuery.Remove(pos, next - pos);
                }
            }

            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    private bool TryComputeFindBarLayout(out FindBarLayout layout)
    {
        layout = default;
        if (Bounds.IsEmpty || Bounds.Width < 140f || Bounds.Height < 42f)
            return false;

        float rightInset = _scrollBar.CanScroll ? 14f : 8f;
        float maxW = Math.Max(0f, Bounds.Width - rightInset - 8f);
        if (maxW < 120f)
            return false;

        float panelW = Math.Min(344f, maxW);
        const float padX = 6f;
        const float padY = 5f;
        const float rowH = 26f;
        const float rowGap = 5f;
        const float btnH = 22f;
        const float gap = 3f;

        bool showReplaceRow = _isReplaceMode && Bounds.Height >= 76f;
        float panelH = showReplaceRow ? (padY * 2f + rowH * 2f + rowGap) : (padY * 2f + rowH);
        MacRect panelRect = new(Bounds.Right - rightInset - panelW, Bounds.Top + 6f, panelW, panelH);

        float row1Y = panelRect.Top + padY;
        float btn1Y = row1Y + (rowH - btnH) * 0.5f;

        MacRect toggleReplaceRect = new(panelRect.Left + padX, btn1Y, 18f, btnH);

        float rightCursor = panelRect.Right - padX;
        MacRect closeRect = new(rightCursor - 20f, btn1Y, 20f, btnH);
        rightCursor = closeRect.Left - gap;
        MacRect nextRect = new(rightCursor - 20f, btn1Y, 20f, btnH);
        rightCursor = nextRect.Left - gap;
        MacRect prevRect = new(rightCursor - 20f, btn1Y, 20f, btnH);
        rightCursor = prevRect.Left - gap - 1f;
        MacRect wholeWordRect = new(rightCursor - 24f, btn1Y, 24f, btnH);
        rightCursor = wholeWordRect.Left - gap;
        MacRect matchCaseRect = new(rightCursor - 24f, btn1Y, 24f, btnH);
        rightCursor = matchCaseRect.Left - 5f;

        float findInputX = toggleReplaceRect.Right + 4f;
        float findInputW = Math.Max(44f, rightCursor - findInputX);
        MacRect findInputRect = new(findInputX, row1Y, findInputW, rowH);

        MacRect replaceInputRect = MacRect.Empty;
        MacRect replaceCurrentRect = MacRect.Empty;
        MacRect replaceAllRect = MacRect.Empty;

        if (showReplaceRow)
        {
            float row2Y = row1Y + rowH + rowGap;
            float btn2Y = row2Y + (rowH - btnH) * 0.5f;
            float rCursor = panelRect.Right - padX;

            replaceAllRect = new MacRect(rCursor - 42f, btn2Y, 42f, btnH);
            rCursor = replaceAllRect.Left - gap;
            replaceCurrentRect = new MacRect(rCursor - 56f, btn2Y, 56f, btnH);
            rCursor = replaceCurrentRect.Left - 5f;

            float repInputW = Math.Max(44f, rCursor - findInputX);
            replaceInputRect = new MacRect(findInputX, row2Y, repInputW, rowH);
        }

        layout = new FindBarLayout(
            panelRect,
            toggleReplaceRect,
            findInputRect,
            matchCaseRect,
            wholeWordRect,
            prevRect,
            nextRect,
            closeRect,
            replaceInputRect,
            replaceCurrentRect,
            replaceAllRect);
        return true;
    }

    private FindBarButtonKind HitTestFindBarButton(MacPoint point)
    {
        if (!TryComputeFindBarLayout(out FindBarLayout layout) || !layout.PanelRect.Contains(point))
            return FindBarButtonKind.None;

        if (layout.ToggleReplaceRect.Contains(point)) return FindBarButtonKind.ToggleReplace;
        if (layout.MatchCaseRect.Contains(point)) return FindBarButtonKind.MatchCase;
        if (layout.WholeWordRect.Contains(point)) return FindBarButtonKind.WholeWord;
        if (layout.PrevMatchRect.Contains(point)) return FindBarButtonKind.PrevMatch;
        if (layout.NextMatchRect.Contains(point)) return FindBarButtonKind.NextMatch;
        if (layout.CloseRect.Contains(point)) return FindBarButtonKind.Close;
        if (!layout.ReplaceCurrentRect.IsEmpty && layout.ReplaceCurrentRect.Contains(point)) return FindBarButtonKind.ReplaceCurrent;
        if (!layout.ReplaceAllRect.IsEmpty && layout.ReplaceAllRect.Contains(point)) return FindBarButtonKind.ReplaceAll;
        return FindBarButtonKind.None;
    }

    private void HandleFindBarPointerPressed(MacPoint point, FindBarLayout layout)
    {
        if (layout.ToggleReplaceRect.Contains(point))
        {
            IsReplaceMode = !IsReplaceMode;
            return;
        }

        if (layout.FindInputRect.Contains(point))
        {
            _findBarFocusField = FindBarFocusField.Find;
            _findQueryCaret = _findQuery.Length;
            _findQuerySelectAll = false;
            ResetCaretBlink();
            InvalidateVisual();
            return;
        }

        if (!layout.ReplaceInputRect.IsEmpty && layout.ReplaceInputRect.Contains(point))
        {
            if (!_isReadOnly)
            {
                _findBarFocusField = FindBarFocusField.Replace;
                _replaceQueryCaret = _replaceQuery.Length;
                _replaceQuerySelectAll = false;
                ResetCaretBlink();
                InvalidateVisual();
            }
            return;
        }

        if (layout.MatchCaseRect.Contains(point))
        {
            FindMatchCase = !FindMatchCase;
            return;
        }

        if (layout.WholeWordRect.Contains(point))
        {
            FindWholeWord = !FindWholeWord;
            return;
        }

        if (layout.PrevMatchRect.Contains(point))
        {
            FindPrevious();
            return;
        }

        if (layout.NextMatchRect.Contains(point))
        {
            FindNext();
            return;
        }

        if (layout.CloseRect.Contains(point))
        {
            CloseFindReplace();
            return;
        }

        if (!layout.ReplaceCurrentRect.IsEmpty && layout.ReplaceCurrentRect.Contains(point))
        {
            ReplaceCurrent();
            return;
        }

        if (!layout.ReplaceAllRect.IsEmpty && layout.ReplaceAllRect.Contains(point))
        {
            ReplaceAll();
        }
    }

    private void DrawFindReplaceOverlayBar(IMacCanvas canvas, MacTheme theme)
    {
        if (!TryComputeFindBarLayout(out FindBarLayout layout))
            return;

        MacCornerRadius panelCorner = new(theme.IsLiquidGlass ? 11f : 8f);

        // macOS frosted glass backdrop + elevation shadow
        canvas.DrawShadow(layout.PanelRect, panelCorner, theme.PopupShadow, squircle: true);
        canvas.DrawBackdropBlur(layout.PanelRect, panelCorner, theme.OverlayGlass, squircle: true);

        MacColor panelFill = theme.IsDark
            ? MacColor.FromRgba(34, 36, 44, theme.IsLiquidGlass ? 0.78 : 0.90)
            : MacColor.FromRgba(248, 249, 252, theme.IsLiquidGlass ? 0.80 : 0.94);
        MacColor panelBorder = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.16)
            : MacColor.FromRgba(0, 0, 0, 0.12);

        canvas.DrawRoundRect(
            layout.PanelRect,
            panelCorner,
            new MacSolidBrush(ApplyElementOpacity(panelFill)),
            stroke: ApplyElementOpacity(panelBorder),
            strokeWidth: 1f,
            squircle: true);

        // Expand/collapse Replace disclosure chevron
        DrawFindBarIconButtonBackground(canvas, layout.ToggleReplaceRect, _hoveredFindButton == FindBarButtonKind.ToggleReplace, isActive: false, theme);
        MacColor iconColor = ApplyElementOpacity(theme.SecondaryLabelColor);
        if (_isReplaceMode)
            DrawChevronDownGlyph(canvas, layout.ToggleReplaceRect.Center, 3.2f, iconColor);
        else
            DrawChevronRightGlyph(canvas, layout.ToggleReplaceRect.Center, 3.2f, iconColor);

        // Find input field + live match count badge
        string countBadge = _findQuery.Length == 0
            ? string.Empty
            : _findMatches.Count == 0
                ? "0/0"
                : string.Format(CultureInfo.InvariantCulture, "{0}/{1}", _activeFindMatchIndex + 1, _findMatches.Count);

        DrawFindBarInputField(
            canvas,
            layout.FindInputRect,
            _findQuery,
            MacLocalization.Current.Pick("查找", "Find"),
            countBadge,
            noMatchesHighlight: _findQuery.Length > 0 && _findMatches.Count == 0,
            isFocusedField: IsFocused && _findBarFocusField == FindBarFocusField.Find,
            isSelectAll: _findQuerySelectAll,
            caretIndex: _findQueryCaret,
            isDisabled: false,
            theme);

        // Match Case (Aa) toggle button
        DrawFindBarToggleChip(
            canvas,
            layout.MatchCaseRect,
            "Aa",
            isActive: _findMatchCase,
            isHovered: _hoveredFindButton == FindBarButtonKind.MatchCase,
            drawBottomRule: false,
            theme);

        // Whole Word (ab) toggle button
        DrawFindBarToggleChip(
            canvas,
            layout.WholeWordRect,
            "ab",
            isActive: _findWholeWord,
            isHovered: _hoveredFindButton == FindBarButtonKind.WholeWord,
            drawBottomRule: true,
            theme);

        // Previous / Next / Close icon buttons
        bool hasMatches = _findMatches.Count > 0;
        MacColor navColor = ApplyElementOpacity(hasMatches ? theme.LabelColor : theme.QuaternaryLabelColor);

        DrawFindBarIconButtonBackground(canvas, layout.PrevMatchRect, _hoveredFindButton == FindBarButtonKind.PrevMatch && hasMatches, isActive: false, theme);
        DrawChevronUpGlyph(canvas, layout.PrevMatchRect.Center, 3.2f, navColor);

        DrawFindBarIconButtonBackground(canvas, layout.NextMatchRect, _hoveredFindButton == FindBarButtonKind.NextMatch && hasMatches, isActive: false, theme);
        DrawChevronDownGlyph(canvas, layout.NextMatchRect.Center, 3.2f, navColor);

        DrawFindBarIconButtonBackground(canvas, layout.CloseRect, _hoveredFindButton == FindBarButtonKind.Close, isActive: false, theme);
        DrawCloseXGlyph(canvas, layout.CloseRect.Center, 3.4f, ApplyElementOpacity(theme.SecondaryLabelColor));

        // Replace row (when expanded)
        if (!layout.ReplaceInputRect.IsEmpty)
        {
            DrawFindBarInputField(
                canvas,
                layout.ReplaceInputRect,
                _replaceQuery,
                MacLocalization.Current.Pick("替换", "Replace"),
                badgeText: string.Empty,
                noMatchesHighlight: false,
                isFocusedField: IsFocused && !_isReadOnly && _findBarFocusField == FindBarFocusField.Replace,
                isSelectAll: _replaceQuerySelectAll,
                caretIndex: _replaceQueryCaret,
                isDisabled: _isReadOnly,
                theme);

            bool canReplace = !_isReadOnly && hasMatches;
            DrawFindBarActionPill(
                canvas,
                layout.ReplaceCurrentRect,
                MacLocalization.Current.Pick("替换", "Replace"),
                canReplace,
                _hoveredFindButton == FindBarButtonKind.ReplaceCurrent && canReplace,
                theme);

            DrawFindBarActionPill(
                canvas,
                layout.ReplaceAllRect,
                MacLocalization.Current.Pick("全部", "All"),
                canReplace,
                _hoveredFindButton == FindBarButtonKind.ReplaceAll && canReplace,
                theme);
        }
    }

    private void DrawFindBarInputField(
        IMacCanvas canvas,
        MacRect rect,
        string value,
        string placeholder,
        string badgeText,
        bool noMatchesHighlight,
        bool isFocusedField,
        bool isSelectAll,
        int caretIndex,
        bool isDisabled,
        MacTheme theme)
    {
        MacCornerRadius corner = new(6f);
        MacColor bg = theme.IsDark
            ? MacColor.FromRgba(16, 18, 24, isDisabled ? 0.45 : 0.72)
            : MacColor.FromRgba(255, 255, 255, isDisabled ? 0.55 : 0.92);
        MacColor stroke = isFocusedField
            ? theme.AccentColor.WithOpacity(0.90)
            : noMatchesHighlight
                ? MacColor.FromHex("#FF453A").WithOpacity(0.75)
                : theme.BorderMid;

        canvas.DrawRoundRect(
            rect,
            corner,
            new MacSolidBrush(ApplyElementOpacity(bg)),
            stroke: ApplyElementOpacity(stroke),
            strokeWidth: isFocusedField ? 1.25f : 0.85f,
            squircle: false);

        float badgeWidth = 0f;
        if (!string.IsNullOrEmpty(badgeText))
        {
            MacTextStyle badgeStyle = new(
                theme.FontFamily,
                10.5f,
                MacFontWeight.Medium,
                Color: ApplyElementOpacity(noMatchesHighlight ? theme.DestructiveColor : theme.SecondaryLabelColor),
                Alignment: MacTextAlignment.End,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.None,
                WordWrap: false);
            badgeWidth = Math.Min(rect.Width * 0.42f, Math.Max(26f, canvas.MeasureText(badgeText, badgeStyle).Width + 6f));
            MacRect badgeRect = new(rect.Right - badgeWidth - 5f, rect.Top, badgeWidth, rect.Height);
            canvas.DrawText(badgeText, badgeRect, badgeStyle);
        }

        MacRect textRect = new(rect.Left + 6f, rect.Top, Math.Max(0f, rect.Width - 12f - badgeWidth), rect.Height);
        if (textRect.Width <= 4f)
            return;

        MacTextStyle textStyle = new(
            theme.FontFamily,
            11.5f,
            MacFontWeight.Regular,
            Color: ApplyElementOpacity(
                value.Length > 0
                    ? (isDisabled ? theme.TertiaryLabelColor : theme.LabelColor)
                    : theme.TertiaryLabelColor),
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis,
            WordWrap: false);

        canvas.Save();
        try
        {
            canvas.ClipRect(textRect);

            if (isFocusedField && isSelectAll && value.Length > 0)
            {
                float selW = Math.Min(textRect.Width, MeasureSegment(canvas, value, textStyle));
                canvas.DrawRoundRect(
                    new MacRect(textRect.X - 1f, textRect.Y + 4f, Math.Max(4f, selW + 2f), Math.Max(4f, textRect.Height - 8f)),
                    new MacCornerRadius(2.5f),
                    new MacSolidBrush(ApplyElementOpacity(theme.AccentSelection)),
                    squircle: false);
            }

            string shown = value.Length > 0 ? value : placeholder;
            canvas.DrawText(shown, textRect, textStyle);

            if (isFocusedField && _caretVisible && !isDisabled)
            {
                int safeCaret = MathHelper.Clamp(caretIndex, 0, value.Length);
                float caretOffset = safeCaret > 0 ? MeasureSegment(canvas, value.Substring(0, safeCaret), textStyle) : 0f;
                float caretX = MathHelper.Clamp(textRect.X + caretOffset, textRect.Left, textRect.Right - 1f);
                canvas.DrawLine(
                    new MacPoint(caretX, textRect.Top + 5f),
                    new MacPoint(caretX, textRect.Bottom - 5f),
                    ApplyElementOpacity(theme.AccentColor),
                    1.4f,
                    roundCap: true);
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void DrawFindBarToggleChip(
        IMacCanvas canvas,
        MacRect rect,
        string label,
        bool isActive,
        bool isHovered,
        bool drawBottomRule,
        MacTheme theme)
    {
        DrawFindBarIconButtonBackground(canvas, rect, isHovered, isActive, theme);
        MacColor fg = isActive ? theme.AccentForegroundColor : theme.SecondaryLabelColor;
        MacTextStyle style = new(
            theme.FontFamily,
            10.5f,
            MacFontWeight.SemiBold,
            Color: ApplyElementOpacity(fg),
            Alignment: MacTextAlignment.Center,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.None,
            WordWrap: false);
        canvas.DrawText(label, rect, style);

        if (drawBottomRule)
        {
            float y = rect.Bottom - 4.5f;
            canvas.DrawLine(
                new MacPoint(rect.Left + 5f, y),
                new MacPoint(rect.Right - 5f, y),
                ApplyElementOpacity(fg.WithOpacity(0.85)),
                1f,
                roundCap: true);
        }
    }

    private void DrawFindBarActionPill(
        IMacCanvas canvas,
        MacRect rect,
        string label,
        bool enabled,
        bool isHovered,
        MacTheme theme)
    {
        MacColor fill = isHovered
            ? theme.ControlHoverBackground
            : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.08) : MacColor.FromRgba(0, 0, 0, 0.055));
        MacColor stroke = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.14)
            : MacColor.FromRgba(0, 0, 0, 0.12);

        canvas.DrawRoundRect(
            rect,
            new MacCornerRadius(5.5f),
            new MacSolidBrush(ApplyElementOpacity(fill)),
            stroke: ApplyElementOpacity(stroke),
            strokeWidth: 0.75f,
            squircle: false);

        MacTextStyle style = new(
            theme.FontFamily,
            11f,
            MacFontWeight.Medium,
            Color: ApplyElementOpacity(enabled ? theme.LabelColor : theme.TertiaryLabelColor),
            Alignment: MacTextAlignment.Center,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis,
            WordWrap: false);
        canvas.DrawText(label, rect, style);
    }

    private void DrawFindBarIconButtonBackground(
        IMacCanvas canvas,
        MacRect rect,
        bool isHovered,
        bool isActive,
        MacTheme theme)
    {
        if (!isHovered && !isActive)
            return;

        MacColor fill = isActive
            ? theme.AccentColor
            : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.11) : MacColor.FromRgba(0, 0, 0, 0.075));
        canvas.DrawRoundRect(
            rect,
            new MacCornerRadius(5f),
            new MacSolidBrush(ApplyElementOpacity(fill)),
            squircle: false);
    }

    private static void DrawChevronRightGlyph(IMacCanvas canvas, MacPoint center, float size, MacColor color)
    {
        canvas.DrawLine(new MacPoint(center.X - size * 0.45f, center.Y - size), new MacPoint(center.X + size * 0.55f, center.Y), color, 1.35f, roundCap: true);
        canvas.DrawLine(new MacPoint(center.X + size * 0.55f, center.Y), new MacPoint(center.X - size * 0.45f, center.Y + size), color, 1.35f, roundCap: true);
    }

    private static void DrawChevronDownGlyph(IMacCanvas canvas, MacPoint center, float size, MacColor color)
    {
        canvas.DrawLine(new MacPoint(center.X - size, center.Y - size * 0.45f), new MacPoint(center.X, center.Y + size * 0.55f), color, 1.35f, roundCap: true);
        canvas.DrawLine(new MacPoint(center.X, center.Y + size * 0.55f), new MacPoint(center.X + size, center.Y - size * 0.45f), color, 1.35f, roundCap: true);
    }

    private static void DrawChevronUpGlyph(IMacCanvas canvas, MacPoint center, float size, MacColor color)
    {
        canvas.DrawLine(new MacPoint(center.X - size, center.Y + size * 0.45f), new MacPoint(center.X, center.Y - size * 0.55f), color, 1.35f, roundCap: true);
        canvas.DrawLine(new MacPoint(center.X, center.Y - size * 0.55f), new MacPoint(center.X + size, center.Y + size * 0.45f), color, 1.35f, roundCap: true);
    }

    private static void DrawCloseXGlyph(IMacCanvas canvas, MacPoint center, float size, MacColor color)
    {
        canvas.DrawLine(new MacPoint(center.X - size, center.Y - size), new MacPoint(center.X + size, center.Y + size), color, 1.35f, roundCap: true);
        canvas.DrawLine(new MacPoint(center.X + size, center.Y - size), new MacPoint(center.X - size, center.Y + size), color, 1.35f, roundCap: true);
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

    private readonly record struct VisualLineRecord(int LogicalLineIndex, int Start, int Length, bool IsFirstOfLogical)
    {
        public int End => Start + Length;
    }

    private readonly record struct FindMatchSpan(int Start, int Length)
    {
        public int End => Start + Length;
    }

    private readonly record struct CodeSnapshot(string Text, int CaretIndex, MacTextSelection Selection);

    private enum FindBarFocusField
    {
        None = 0,
        Find = 1,
        Replace = 2
    }

    private enum FindBarButtonKind
    {
        None = 0,
        ToggleReplace = 1,
        MatchCase = 2,
        WholeWord = 3,
        PrevMatch = 4,
        NextMatch = 5,
        Close = 6,
        ReplaceCurrent = 7,
        ReplaceAll = 8
    }

    private readonly record struct FindBarLayout(
        MacRect PanelRect,
        MacRect ToggleReplaceRect,
        MacRect FindInputRect,
        MacRect MatchCaseRect,
        MacRect WholeWordRect,
        MacRect PrevMatchRect,
        MacRect NextMatchRect,
        MacRect CloseRect,
        MacRect ReplaceInputRect,
        MacRect ReplaceCurrentRect,
        MacRect ReplaceAllRect);

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Document;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_placeholder))
            return _placeholder!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Code Editor";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => _text;

    /// <inheritdoc />
    public override bool GetAccessibilityReadOnlyState() => _isReadOnly;
}

using System.Text.RegularExpressions;
using MacUI.Sharp.Abstractions;

namespace MacUI.Sharp.Binding;

/// <summary>
/// Composable rule-based validator producing <see cref="MacValidationResult"/> outcomes
/// for form fields, input controls, and view-model properties.
/// </summary>
/// <typeparam name="T">Type of value being validated.</typeparam>
public sealed class MacValidator<T>
{
    private readonly List<RuleEntry> _rules = new();

    /// <summary>
    /// Number of rules currently registered in this validator.
    /// </summary>
    public int RuleCount => _rules.Count;

    /// <summary>
    /// Adds a predicate-based validation rule. When <paramref name="predicate"/> returns <see langword="false"/>,
    /// the rule emits a validation result with <paramref name="errorMessage"/> and <paramref name="severity"/>.
    /// </summary>
    public MacValidator<T> AddRule(
        Func<T, bool> predicate,
        string errorMessage,
        MacValidationSeverity severity = MacValidationSeverity.Error)
    {
        if (predicate == null)
            throw new ArgumentNullException(nameof(predicate));
        if (errorMessage == null)
            throw new ArgumentNullException(nameof(errorMessage));

        _rules.Add(new RuleEntry(predicate, errorMessage, severity));
        return this;
    }

    /// <summary>
    /// Removes all validation rules from this validator.
    /// </summary>
    public void ClearRules() => _rules.Clear();

    /// <summary>
    /// Evaluates all rules against <paramref name="value"/> and returns the highest-severity failure,
    /// or <see cref="MacValidationResult.Success"/> if every rule passes.
    /// </summary>
    public MacValidationResult Validate(T value)
    {
        MacValidationResult? worst = null;

        for (int i = 0; i < _rules.Count; i++)
        {
            RuleEntry rule = _rules[i];
            if (rule.Predicate(value))
                continue;

            MacValidationResult result = CreateResult(rule.Severity, rule.ErrorMessage);
            if (worst == null || result.Severity > worst.Severity)
            {
                worst = result;
                if (worst.Severity == MacValidationSeverity.Error)
                    break;
            }
        }

        return worst ?? MacValidationResult.Success;
    }

    /// <summary>
    /// Evaluates all rules against <paramref name="value"/> and returns every failed rule's result
    /// in registration order. Returns an empty list if all rules pass.
    /// </summary>
    public IReadOnlyList<MacValidationResult> ValidateAll(T value)
    {
        if (_rules.Count == 0)
            return Array.Empty<MacValidationResult>();

        List<MacValidationResult>? results = null;
        for (int i = 0; i < _rules.Count; i++)
        {
            RuleEntry rule = _rules[i];
            if (!rule.Predicate(value))
            {
                results ??= new List<MacValidationResult>();
                results.Add(CreateResult(rule.Severity, rule.ErrorMessage));
            }
        }

        return results != null ? (IReadOnlyList<MacValidationResult>)results : Array.Empty<MacValidationResult>();
    }

    private static MacValidationResult CreateResult(MacValidationSeverity severity, string message) =>
        severity switch
        {
            MacValidationSeverity.Error => MacValidationResult.Error(message),
            MacValidationSeverity.Warning => MacValidationResult.Warning(message),
            MacValidationSeverity.Info => MacValidationResult.Info(message),
            _ => new MacValidationResult(true, MacValidationSeverity.None, message)
        };

    private readonly struct RuleEntry
    {
        public RuleEntry(Func<T, bool> predicate, string errorMessage, MacValidationSeverity severity)
        {
            Predicate = predicate;
            ErrorMessage = errorMessage;
            Severity = severity;
        }

        public Func<T, bool> Predicate { get; }
        public string ErrorMessage { get; }
        public MacValidationSeverity Severity { get; }
    }
}

/// <summary>
/// Built-in reusable validation predicates for <see cref="MacValidator{T}"/> and direct form validation.
/// </summary>
public static class MacValidationRules
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Validates that a string is neither null, empty, nor whitespace-only.
    /// </summary>
    public static bool Required(string? value) => !string.IsNullOrWhiteSpace(value);

    /// <summary>
    /// Returns a predicate validating that a string is neither null, empty, nor whitespace-only.
    /// </summary>
    public static Func<string?, bool> Required() => Required;

    /// <summary>
    /// Validates that a string's length is at least <paramref name="minLength"/>.
    /// </summary>
    public static bool MinLength(string? value, int minLength)
    {
        if (minLength < 0)
            throw new ArgumentOutOfRangeException(nameof(minLength), "Minimum length cannot be negative.");

        return (value?.Length ?? 0) >= minLength;
    }

    /// <summary>
    /// Returns a predicate validating that a string's length is at least <paramref name="minLength"/>.
    /// </summary>
    public static Func<string?, bool> MinLength(int minLength)
    {
        if (minLength < 0)
            throw new ArgumentOutOfRangeException(nameof(minLength), "Minimum length cannot be negative.");

        return value => (value?.Length ?? 0) >= minLength;
    }

    /// <summary>
    /// Validates that a string's length does not exceed <paramref name="maxLength"/>.
    /// </summary>
    public static bool MaxLength(string? value, int maxLength)
    {
        if (maxLength < 0)
            throw new ArgumentOutOfRangeException(nameof(maxLength), "Maximum length cannot be negative.");

        return (value?.Length ?? 0) <= maxLength;
    }

    /// <summary>
    /// Returns a predicate validating that a string's length does not exceed <paramref name="maxLength"/>.
    /// </summary>
    public static Func<string?, bool> MaxLength(int maxLength)
    {
        if (maxLength < 0)
            throw new ArgumentOutOfRangeException(nameof(maxLength), "Maximum length cannot be negative.");

        return value => (value?.Length ?? 0) <= maxLength;
    }

    /// <summary>
    /// Validates that <paramref name="value"/> falls inclusively within [<paramref name="min"/>, <paramref name="max"/>].
    /// </summary>
    public static bool Range<T>(T value, T min, T max) where T : IComparable<T>
    {
        if (min == null) throw new ArgumentNullException(nameof(min));
        if (max == null) throw new ArgumentNullException(nameof(max));
        if (min.CompareTo(max) > 0)
            throw new ArgumentException("Minimum bound cannot exceed maximum bound.", nameof(min));

        if (value == null)
            return false;

        return value.CompareTo(min) >= 0 && value.CompareTo(max) <= 0;
    }

    /// <summary>
    /// Returns a predicate validating that values fall inclusively within [<paramref name="min"/>, <paramref name="max"/>].
    /// </summary>
    public static Func<T, bool> Range<T>(T min, T max) where T : IComparable<T>
    {
        if (min == null) throw new ArgumentNullException(nameof(min));
        if (max == null) throw new ArgumentNullException(nameof(max));
        if (min.CompareTo(max) > 0)
            throw new ArgumentException("Minimum bound cannot exceed maximum bound.", nameof(min));

        return value => value != null && value.CompareTo(min) >= 0 && value.CompareTo(max) <= 0;
    }

    /// <summary>
    /// Validates that <paramref name="value"/> is a syntactically well-formed email address.
    /// </summary>
    public static bool Email(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return false;

        string s = value!;
        if (s.Length > 254)
            return false;

        int atIndex = s.IndexOf('@');
        if (atIndex <= 0 || atIndex == s.Length - 1)
            return false;

        // Must contain exactly one '@'
        if (s.IndexOf('@', atIndex + 1) >= 0)
            return false;

        // Disallow whitespace and control characters anywhere
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (char.IsWhiteSpace(c) || char.IsControl(c))
                return false;
        }

        string local = s.Substring(0, atIndex);
        string domain = s.Substring(atIndex + 1);

        if (local.Length > 64 || local[0] == '.' || local[local.Length - 1] == '.')
            return false;
        if (local.IndexOf("..", StringComparison.Ordinal) >= 0)
            return false;

        if (domain.Length < 3 || domain[0] == '.' || domain[domain.Length - 1] == '.')
            return false;
        if (domain.IndexOf("..", StringComparison.Ordinal) >= 0)
            return false;

        int lastDot = domain.LastIndexOf('.');
        if (lastDot <= 0 || domain.Length - lastDot - 1 < 2)
            return false;

        // Validate each domain label
        int labelStart = 0;
        for (int i = 0; i <= domain.Length; i++)
        {
            if (i == domain.Length || domain[i] == '.')
            {
                int labelLen = i - labelStart;
                if (labelLen <= 0 || labelLen > 63)
                    return false;
                if (domain[labelStart] == '-' || domain[i - 1] == '-')
                    return false;

                for (int j = labelStart; j < i; j++)
                {
                    char ch = domain[j];
                    bool validDomainChar =
                        (ch >= 'a' && ch <= 'z') ||
                        (ch >= 'A' && ch <= 'Z') ||
                        (ch >= '0' && ch <= '9') ||
                        ch == '-';
                    if (!validDomainChar)
                        return false;
                }

                labelStart = i + 1;
            }
        }

        // TLD must be alphabetic (or punycode xn--)
        string tld = domain.Substring(lastDot + 1);
        bool allLetters = true;
        for (int i = 0; i < tld.Length; i++)
        {
            char c = tld[i];
            if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')))
            {
                allLetters = false;
                break;
            }
        }

        if (!allLetters && !tld.StartsWith("xn--", StringComparison.OrdinalIgnoreCase))
            return false;

        return true;
    }

    /// <summary>
    /// Returns a predicate validating that a string is a syntactically well-formed email address.
    /// </summary>
    public static Func<string?, bool> Email() => Email;

    /// <summary>
    /// Validates that <paramref name="value"/> matches the regular expression <paramref name="regexPattern"/>.
    /// </summary>
    public static bool Pattern(string? value, string regexPattern, RegexOptions options = RegexOptions.None)
    {
        if (regexPattern == null)
            throw new ArgumentNullException(nameof(regexPattern));
        if (value == null)
            return false;

        return Regex.IsMatch(value, regexPattern, options, RegexTimeout);
    }

    /// <summary>
    /// Returns a compiled predicate validating that strings match <paramref name="regexPattern"/>.
    /// </summary>
    public static Func<string?, bool> Pattern(string regexPattern, RegexOptions options = RegexOptions.None)
    {
        if (regexPattern == null)
            throw new ArgumentNullException(nameof(regexPattern));

        var regex = new Regex(regexPattern, options | RegexOptions.Compiled, RegexTimeout);
        return value => value != null && regex.IsMatch(value);
    }
}

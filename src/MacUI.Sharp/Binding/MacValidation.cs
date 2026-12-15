using System.Collections;
using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;

namespace MacUI.Sharp.Binding;

/// <summary>
/// Contract implemented by validatable controls and form fields exposing their current
/// <see cref="MacValidationResult"/>, explicit synchronous validation, and state change notifications.
/// </summary>
public interface IMacValidatable
{
    /// <summary>
    /// Current validation outcome for this element or field.
    /// </summary>
    MacValidationResult ValidationState { get; set; }

    /// <summary>
    /// Runs validation rules, updates <see cref="ValidationState"/>, and returns the resulting outcome.
    /// </summary>
    /// <returns>The updated <see cref="MacValidationResult"/> for this element or field.</returns>
    MacValidationResult Validate();

    /// <summary>
    /// Raised whenever <see cref="ValidationState"/> changes.
    /// </summary>
    event Action<MacValidationResult>? ValidationStateChanged;
}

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
    /// <param name="predicate">Predicate returning <see langword="true"/> when the value satisfies the rule.</param>
    /// <param name="errorMessage">Diagnostic message emitted when <paramref name="predicate"/> returns <see langword="false"/>.</param>
    /// <param name="severity">Severity level of the emitted validation result. Defaults to <see cref="MacValidationSeverity.Error"/>.</param>
    /// <returns>This <see cref="MacValidator{T}"/> instance for fluent rule chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="predicate"/> or <paramref name="errorMessage"/> is <see langword="null"/>.</exception>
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
    /// <param name="value">The value to validate against registered rules.</param>
    /// <returns>The highest-severity failed <see cref="MacValidationResult"/>, or <see cref="MacValidationResult.Success"/> when all rules pass.</returns>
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
    /// <param name="value">The value to validate against registered rules.</param>
    /// <returns>A read-only list of failed <see cref="MacValidationResult"/> outcomes in registration order, or an empty list if all rules pass.</returns>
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
    /// <param name="value">The string value to validate.</param>
    /// <returns><see langword="true"/> if <paramref name="value"/> contains non-whitespace characters; otherwise, <see langword="false"/>.</returns>
    public static bool Required(string? value) => !string.IsNullOrWhiteSpace(value);

    /// <summary>
    /// Returns a predicate validating that a string is neither null, empty, nor whitespace-only.
    /// </summary>
    /// <returns>A reusable predicate returning <see langword="true"/> for non-empty, non-whitespace strings.</returns>
    public static Func<string?, bool> Required() => Required;

    /// <summary>
    /// Validates that a string's length is at least <paramref name="minLength"/>.
    /// </summary>
    /// <param name="value">The string value to validate; <see langword="null"/> is treated as length <c>0</c>.</param>
    /// <param name="minLength">The minimum inclusive character length required (must be non-negative).</param>
    /// <returns><see langword="true"/> if the string length is at least <paramref name="minLength"/>; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="minLength"/> is negative.</exception>
    public static bool MinLength(string? value, int minLength)
    {
        if (minLength < 0)
            throw new ArgumentOutOfRangeException(nameof(minLength), "Minimum length cannot be negative.");

        return (value?.Length ?? 0) >= minLength;
    }

    /// <summary>
    /// Returns a predicate validating that a string's length is at least <paramref name="minLength"/>.
    /// </summary>
    /// <param name="minLength">The minimum inclusive character length required (must be non-negative).</param>
    /// <returns>A reusable predicate enforcing the minimum string length.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="minLength"/> is negative.</exception>
    public static Func<string?, bool> MinLength(int minLength)
    {
        if (minLength < 0)
            throw new ArgumentOutOfRangeException(nameof(minLength), "Minimum length cannot be negative.");

        return value => (value?.Length ?? 0) >= minLength;
    }

    /// <summary>
    /// Validates that a string's length does not exceed <paramref name="maxLength"/>.
    /// </summary>
    /// <param name="value">The string value to validate; <see langword="null"/> is treated as length <c>0</c>.</param>
    /// <param name="maxLength">The maximum inclusive character length permitted (must be non-negative).</param>
    /// <returns><see langword="true"/> if the string length does not exceed <paramref name="maxLength"/>; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxLength"/> is negative.</exception>
    public static bool MaxLength(string? value, int maxLength)
    {
        if (maxLength < 0)
            throw new ArgumentOutOfRangeException(nameof(maxLength), "Maximum length cannot be negative.");

        return (value?.Length ?? 0) <= maxLength;
    }

    /// <summary>
    /// Returns a predicate validating that a string's length does not exceed <paramref name="maxLength"/>.
    /// </summary>
    /// <param name="maxLength">The maximum inclusive character length permitted (must be non-negative).</param>
    /// <returns>A reusable predicate enforcing the maximum string length.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxLength"/> is negative.</exception>
    public static Func<string?, bool> MaxLength(int maxLength)
    {
        if (maxLength < 0)
            throw new ArgumentOutOfRangeException(nameof(maxLength), "Maximum length cannot be negative.");

        return value => (value?.Length ?? 0) <= maxLength;
    }

    /// <summary>
    /// Validates that <paramref name="value"/> falls inclusively within [<paramref name="min"/>, <paramref name="max"/>].
    /// </summary>
    /// <typeparam name="T">Comparable type of the value and bounds.</typeparam>
    /// <param name="value">The value to test against the inclusive range.</param>
    /// <param name="min">The inclusive lower bound.</param>
    /// <param name="max">The inclusive upper bound.</param>
    /// <returns><see langword="true"/> if <paramref name="value"/> is non-null and within [<paramref name="min"/>, <paramref name="max"/>]; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="min"/> or <paramref name="max"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="min"/> is greater than <paramref name="max"/>.</exception>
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
    /// <typeparam name="T">Comparable type of the value and bounds.</typeparam>
    /// <param name="min">The inclusive lower bound.</param>
    /// <param name="max">The inclusive upper bound.</param>
    /// <returns>A reusable predicate enforcing the inclusive range [<paramref name="min"/>, <paramref name="max"/>].</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="min"/> or <paramref name="max"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="min"/> is greater than <paramref name="max"/>.</exception>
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
    /// <param name="value">The email address string to validate.</param>
    /// <returns><see langword="true"/> if <paramref name="value"/> conforms to standard email address syntax; otherwise, <see langword="false"/>.</returns>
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
    /// <returns>A reusable predicate returning <see langword="true"/> for syntactically valid email addresses.</returns>
    public static Func<string?, bool> Email() => Email;

    /// <summary>
    /// Validates that <paramref name="value"/> matches the regular expression <paramref name="regexPattern"/>.
    /// </summary>
    /// <param name="value">The input string to match against <paramref name="regexPattern"/>.</param>
    /// <param name="regexPattern">The regular expression pattern to evaluate.</param>
    /// <param name="options">Optional <see cref="RegexOptions"/> controlling pattern matching behavior.</param>
    /// <returns><see langword="true"/> if <paramref name="value"/> is non-null and matches <paramref name="regexPattern"/>; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="regexPattern"/> is <see langword="null"/>.</exception>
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
    /// <param name="regexPattern">The regular expression pattern to compile.</param>
    /// <param name="options">Optional <see cref="RegexOptions"/> combined with <see cref="RegexOptions.Compiled"/>.</param>
    /// <returns>A reusable compiled predicate testing non-null strings against <paramref name="regexPattern"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="regexPattern"/> is <see langword="null"/>.</exception>
    public static Func<string?, bool> Pattern(string regexPattern, RegexOptions options = RegexOptions.None)
    {
        if (regexPattern == null)
            throw new ArgumentNullException(nameof(regexPattern));

        var regex = new Regex(regexPattern, options | RegexOptions.Compiled, RegexTimeout);
        return value => value != null && regex.IsMatch(value);
    }
}

/// <summary>
/// Asynchronous composable validator supporting cooperative cancellation of superseded runs
/// when new validation requests arrive before an earlier async check completes.
/// </summary>
/// <typeparam name="T">Type of value being validated.</typeparam>
public sealed class MacAsyncValidator<T> : IDisposable
{
    private readonly List<Func<T, CancellationToken, Task<MacValidationResult>>> _rules = new();
    private readonly object _sync = new();
    private CancellationTokenSource? _activeCts;
    private int _activeRuns;

    /// <summary>
    /// Raised whenever <see cref="IsValidating"/> transitions between <see langword="false"/> and <see langword="true"/>.
    /// </summary>
    public event Action<bool>? IsValidatingChanged;

    /// <summary>
    /// Number of rules currently registered in this asynchronous validator.
    /// </summary>
    public int RuleCount
    {
        get
        {
            lock (_sync)
                return _rules.Count;
        }
    }

    /// <summary>
    /// Indicates whether at least one asynchronous validation run is currently in flight.
    /// </summary>
    public bool IsValidating
    {
        get
        {
            lock (_sync)
                return _activeRuns > 0;
        }
    }

    /// <summary>
    /// Adds an asynchronous validation rule receiving a <see cref="CancellationToken"/> that is
    /// automatically canceled if a newer validation run supersedes this run.
    /// </summary>
    /// <param name="rule">Asynchronous validation delegate returning a <see cref="MacValidationResult"/>.</param>
    /// <returns>This <see cref="MacAsyncValidator{T}"/> instance for fluent rule chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="rule"/> is <see langword="null"/>.</exception>
    public MacAsyncValidator<T> AddRule(Func<T, CancellationToken, Task<MacValidationResult>> rule)
    {
        if (rule == null)
            throw new ArgumentNullException(nameof(rule));

        lock (_sync)
            _rules.Add(rule);

        return this;
    }

    /// <summary>
    /// Adds an asynchronous validation rule that does not accept a <see cref="CancellationToken"/>.
    /// Superseded runs are still canceled before and after awaiting the rule.
    /// </summary>
    /// <param name="rule">Asynchronous validation delegate returning a <see cref="MacValidationResult"/>.</param>
    /// <returns>This <see cref="MacAsyncValidator{T}"/> instance for fluent rule chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="rule"/> is <see langword="null"/>.</exception>
    public MacAsyncValidator<T> AddRule(Func<T, Task<MacValidationResult>> rule)
    {
        if (rule == null)
            throw new ArgumentNullException(nameof(rule));

        return AddRule((value, _) => rule(value));
    }

    /// <summary>
    /// Adds a synchronous predicate rule to run alongside asynchronous rules in registration order.
    /// </summary>
    /// <param name="predicate">Synchronous predicate returning <see langword="true"/> when the value satisfies the rule.</param>
    /// <param name="errorMessage">Diagnostic message emitted when <paramref name="predicate"/> returns <see langword="false"/>.</param>
    /// <param name="severity">Severity level of the emitted validation result. Defaults to <see cref="MacValidationSeverity.Error"/>.</param>
    /// <returns>This <see cref="MacAsyncValidator{T}"/> instance for fluent rule chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="predicate"/> or <paramref name="errorMessage"/> is <see langword="null"/>.</exception>
    public MacAsyncValidator<T> AddRule(
        Func<T, bool> predicate,
        string errorMessage,
        MacValidationSeverity severity = MacValidationSeverity.Error)
    {
        if (predicate == null)
            throw new ArgumentNullException(nameof(predicate));
        if (errorMessage == null)
            throw new ArgumentNullException(nameof(errorMessage));

        return AddRule((value, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            MacValidationResult result = predicate(value)
                ? MacValidationResult.Success
                : CreateResult(severity, errorMessage);
            return Task.FromResult(result);
        });
    }

    /// <summary>
    /// Removes all registered validation rules.
    /// </summary>
    public void ClearRules()
    {
        lock (_sync)
            _rules.Clear();
    }

    /// <summary>
    /// Cancels any currently running asynchronous validation pass.
    /// </summary>
    public void CancelPending()
    {
        CancellationTokenSource? active;
        lock (_sync)
            active = _activeCts;

        if (active != null)
        {
            try
            {
                if (!active.IsCancellationRequested)
                    active.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Run finished concurrently.
            }
        }
    }

    /// <summary>
    /// Evaluates registered rules asynchronously against <paramref name="value"/>, canceling any prior
    /// in-flight run, and returns the highest-severity failure or <see cref="MacValidationResult.Success"/>.
    /// </summary>
    /// <param name="value">The value to validate asynchronously.</param>
    /// <param name="cancellationToken">Optional external token that cancels this validation pass.</param>
    /// <returns>A task resolving to the highest-severity non-success <see cref="MacValidationResult"/>, or <see cref="MacValidationResult.Success"/> if all rules pass.</returns>
    public async Task<MacValidationResult> ValidateAsync(T value, CancellationToken cancellationToken = default)
    {
        CancellationTokenSource runCts = cancellationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
            : new CancellationTokenSource();

        Func<T, CancellationToken, Task<MacValidationResult>>[] snapshot;
        CancellationTokenSource? previousCts;
        bool becameValidating;

        lock (_sync)
        {
            snapshot = _rules.Count > 0
                ? _rules.ToArray()
                : Array.Empty<Func<T, CancellationToken, Task<MacValidationResult>>>();
            previousCts = _activeCts;
            _activeCts = runCts;
            _activeRuns++;
            becameValidating = _activeRuns == 1;
        }

        if (previousCts != null)
        {
            try
            {
                if (!previousCts.IsCancellationRequested)
                    previousCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Previous run already completed and disposed its token source.
            }
        }

        try
        {
            if (becameValidating)
                IsValidatingChanged?.Invoke(true);

            CancellationToken token = runCts.Token;
            token.ThrowIfCancellationRequested();

            MacValidationResult? worst = null;
            for (int i = 0; i < snapshot.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                Task<MacValidationResult>? ruleTask = snapshot[i](value, token);
                MacValidationResult result = (ruleTask != null ? await ruleTask : null) ?? MacValidationResult.Success;
                token.ThrowIfCancellationRequested();

                if (!result.IsValid || result.Severity != MacValidationSeverity.None)
                {
                    if (worst == null ||
                        (!result.IsValid && worst.IsValid) ||
                        result.Severity > worst.Severity)
                    {
                        worst = result;
                        if (!worst.IsValid && worst.Severity == MacValidationSeverity.Error)
                            break;
                    }
                }
            }

            return worst ?? MacValidationResult.Success;
        }
        finally
        {
            bool becameIdle;
            lock (_sync)
            {
                if (ReferenceEquals(_activeCts, runCts))
                    _activeCts = null;
                _activeRuns--;
                becameIdle = _activeRuns == 0;
            }

            runCts.Dispose();

            if (becameIdle)
                IsValidatingChanged?.Invoke(false);
        }
    }

    /// <summary>
    /// Evaluates every registered rule asynchronously against <paramref name="value"/>, canceling any
    /// prior in-flight run, and returns all non-success validation outcomes in registration order.
    /// </summary>
    /// <param name="value">The value to validate asynchronously.</param>
    /// <param name="cancellationToken">Optional external token that cancels this validation pass.</param>
    /// <returns>A task resolving to a read-only list of all non-success <see cref="MacValidationResult"/> outcomes, or an empty list if all rules pass.</returns>
    public async Task<IReadOnlyList<MacValidationResult>> ValidateAllAsync(
        T value,
        CancellationToken cancellationToken = default)
    {
        CancellationTokenSource runCts = cancellationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
            : new CancellationTokenSource();

        Func<T, CancellationToken, Task<MacValidationResult>>[] snapshot;
        CancellationTokenSource? previousCts;
        bool becameValidating;

        lock (_sync)
        {
            snapshot = _rules.Count > 0
                ? _rules.ToArray()
                : Array.Empty<Func<T, CancellationToken, Task<MacValidationResult>>>();
            previousCts = _activeCts;
            _activeCts = runCts;
            _activeRuns++;
            becameValidating = _activeRuns == 1;
        }

        if (previousCts != null)
        {
            try
            {
                if (!previousCts.IsCancellationRequested)
                    previousCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Previous run already completed and disposed its token source.
            }
        }

        try
        {
            if (becameValidating)
                IsValidatingChanged?.Invoke(true);

            CancellationToken token = runCts.Token;
            token.ThrowIfCancellationRequested();

            List<MacValidationResult>? results = null;
            for (int i = 0; i < snapshot.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                Task<MacValidationResult>? ruleTask = snapshot[i](value, token);
                MacValidationResult result = (ruleTask != null ? await ruleTask : null) ?? MacValidationResult.Success;
                token.ThrowIfCancellationRequested();

                if (!result.IsValid || result.Severity != MacValidationSeverity.None)
                {
                    results ??= new List<MacValidationResult>();
                    results.Add(result);
                }
            }

            return results != null
                ? (IReadOnlyList<MacValidationResult>)results
                : Array.Empty<MacValidationResult>();
        }
        finally
        {
            bool becameIdle;
            lock (_sync)
            {
                if (ReferenceEquals(_activeCts, runCts))
                    _activeCts = null;
                _activeRuns--;
                becameIdle = _activeRuns == 0;
            }

            runCts.Dispose();

            if (becameIdle)
                IsValidatingChanged?.Invoke(false);
        }
    }

    /// <summary>
    /// Cancels any currently running asynchronous validation pass and releases validator resources.
    /// </summary>
    public void Dispose()
    {
        CancelPending();
    }

    private static MacValidationResult CreateResult(MacValidationSeverity severity, string message) =>
        severity switch
        {
            MacValidationSeverity.Error => MacValidationResult.Error(message),
            MacValidationSeverity.Warning => MacValidationResult.Warning(message),
            MacValidationSeverity.Info => MacValidationResult.Info(message),
            _ => new MacValidationResult(true, MacValidationSeverity.None, message)
        };
}

/// <summary>
/// Zero-reflection bridge connecting standard .NET <see cref="INotifyDataErrorInfo"/> ViewModels
/// directly to <see cref="IMacValidatable"/> controls or custom <see cref="MacValidationResult"/> callbacks.
/// </summary>
public static class MacDataErrorInfoBinder
{
    /// <summary>
    /// Evaluates the current errors reported by <paramref name="source"/> for <paramref name="propertyName"/>
    /// and converts them to a <see cref="MacValidationResult"/>.
    /// </summary>
    /// <param name="source">The <see cref="INotifyDataErrorInfo"/> view model or entity to query.</param>
    /// <param name="propertyName">The property name to query, or <see langword="null"/>/empty for entity-level errors.</param>
    /// <returns>The highest-severity <see cref="MacValidationResult"/> reported for <paramref name="propertyName"/>, or <see cref="MacValidationResult.Success"/> when no errors exist.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is <see langword="null"/>.</exception>
    public static MacValidationResult Evaluate(INotifyDataErrorInfo source, string? propertyName)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        IEnumerable? errors = source.GetErrors(propertyName);
        if (errors == null)
            return MacValidationResult.Success;

        MacValidationResult? worst = null;
        foreach (object? entry in errors)
        {
            if (entry == null)
                continue;

            if (entry is MacValidationResult vr)
            {
                if (!vr.IsValid || vr.Severity != MacValidationSeverity.None)
                {
                    if (worst == null ||
                        (!vr.IsValid && worst.IsValid) ||
                        vr.Severity > worst.Severity)
                    {
                        worst = vr;
                        if (!worst.IsValid && worst.Severity == MacValidationSeverity.Error)
                            return worst;
                    }
                }

                continue;
            }

            string? message = entry.ToString();
            if (!string.IsNullOrWhiteSpace(message))
                return MacValidationResult.Error(message!);
        }

        return worst ?? MacValidationResult.Success;
    }

    /// <summary>
    /// Subscribes to <see cref="INotifyDataErrorInfo.ErrorsChanged"/> on <paramref name="source"/> for
    /// <paramref name="propertyName"/>, immediately invokes <paramref name="applyResult"/> with the current
    /// validation state, and updates automatically whenever errors change.
    /// </summary>
    /// <param name="source">The <see cref="INotifyDataErrorInfo"/> source to observe.</param>
    /// <param name="propertyName">The property name to observe, or an empty string to observe all property and entity-level errors.</param>
    /// <param name="applyResult">Callback invoked immediately and whenever matching errors change.</param>
    /// <returns>An <see cref="IDisposable"/> handle that unsubscribes from <see cref="INotifyDataErrorInfo.ErrorsChanged"/> when disposed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> or <paramref name="applyResult"/> is <see langword="null"/>.</exception>
    public static IDisposable Bind(
        INotifyDataErrorInfo source,
        string propertyName,
        Action<MacValidationResult> applyResult)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));
        if (applyResult == null)
            throw new ArgumentNullException(nameof(applyResult));

        string targetProperty = propertyName ?? string.Empty;

        void Sync() => applyResult(Evaluate(source, targetProperty));

        Sync();

        EventHandler<DataErrorsChangedEventArgs> handler = (_, e) =>
        {
            if (targetProperty.Length == 0 ||
                string.IsNullOrEmpty(e.PropertyName) ||
                string.Equals(e.PropertyName, targetProperty, StringComparison.Ordinal))
            {
                Sync();
            }
        };

        source.ErrorsChanged += handler;
        return new DataErrorSubscription(source, handler);
    }

    /// <summary>
    /// Subscribes to <see cref="INotifyDataErrorInfo.ErrorsChanged"/> on <paramref name="source"/> for
    /// <paramref name="propertyName"/> and synchronizes <see cref="IMacValidatable.ValidationState"/> on
    /// <paramref name="target"/>.
    /// </summary>
    /// <param name="source">The <see cref="INotifyDataErrorInfo"/> source to observe.</param>
    /// <param name="propertyName">The property name to observe, or an empty string to observe all property and entity-level errors.</param>
    /// <param name="target">The <see cref="IMacValidatable"/> control or field whose <see cref="IMacValidatable.ValidationState"/> is updated.</param>
    /// <returns>An <see cref="IDisposable"/> handle that unsubscribes from <see cref="INotifyDataErrorInfo.ErrorsChanged"/> when disposed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    public static IDisposable Bind(
        INotifyDataErrorInfo source,
        string propertyName,
        IMacValidatable target)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));
        if (target == null)
            throw new ArgumentNullException(nameof(target));

        return Bind(source, propertyName, result => target.ValidationState = result);
    }

    private sealed class DataErrorSubscription : IDisposable
    {
        private INotifyDataErrorInfo? _source;
        private readonly EventHandler<DataErrorsChangedEventArgs> _handler;

        public DataErrorSubscription(
            INotifyDataErrorInfo source,
            EventHandler<DataErrorsChangedEventArgs> handler)
        {
            _source = source;
            _handler = handler;
        }

        public void Dispose()
        {
            INotifyDataErrorInfo? source = Interlocked.Exchange(ref _source, null);
            if (source != null)
                source.ErrorsChanged -= _handler;
        }
    }
}

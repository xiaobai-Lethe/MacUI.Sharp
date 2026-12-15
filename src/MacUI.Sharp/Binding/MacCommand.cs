using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace MacUI.Sharp.Binding;

/// <summary>
/// Extended <see cref="ICommand"/> contract supporting explicit <see cref="NotifyCanExecuteChanged"/> triggers.
/// </summary>
public interface IMacCommand : ICommand
{
    /// <summary>
    /// Raises <see cref="ICommand.CanExecuteChanged"/> so bound controls re-query <see cref="ICommand.CanExecute"/>.
    /// </summary>
    void NotifyCanExecuteChanged();
}

/// <summary>
/// Asynchronous <see cref="IMacCommand"/> contract exposing running state, awaitable execution,
/// and cooperative cancellation support.
/// </summary>
public interface IMacAsyncCommand : IMacCommand
{
    /// <summary>
    /// Indicates whether one or more executions of this command are currently in progress.
    /// </summary>
    bool IsRunning { get; }

    /// <summary>
    /// Indicates whether this command supports cancellation and has an active uncanceled execution.
    /// </summary>
    bool CanBeCanceled { get; }

    /// <summary>
    /// Executes the command asynchronously when <see cref="ICommand.CanExecute"/> allows execution.
    /// </summary>
    /// <param name="parameter">Optional command parameter passed to the asynchronous execution delegate.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous command execution.</returns>
    Task ExecuteAsync(object? parameter = null);

    /// <summary>
    /// Requests cooperative cancellation of any currently running execution when supported.
    /// </summary>
    void Cancel();

    /// <summary>
    /// Raised whenever <see cref="IsRunning"/> transitions between <see langword="false"/> and <see langword="true"/>.
    /// </summary>
    event Action<bool>? IsRunningChanged;
}

/// <summary>
/// Parameterless delegate command implementing <see cref="IMacCommand"/>.
/// </summary>
public sealed class MacRelayCommand : IMacCommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    /// <summary>
    /// Raised when changes occur that affect whether the command should execute.
    /// </summary>
    public event EventHandler? CanExecuteChanged;

    /// <summary>
    /// Initializes a new relay command with <paramref name="execute"/> and an optional <paramref name="canExecute"/> predicate.
    /// </summary>
    /// <param name="execute">The delegate invoked when the command executes.</param>
    /// <param name="canExecute">Optional predicate determining whether the command can execute. When <see langword="null"/>, the command is always executable.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="execute"/> is <see langword="null"/>.</exception>
    public MacRelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    /// <summary>
    /// Determines whether this command can execute in its current state.
    /// </summary>
    /// <param name="parameter">Ignored by this parameterless command.</param>
    /// <returns><see langword="true"/> if the command can execute; otherwise, <see langword="false"/>.</returns>
    public bool CanExecute(object? parameter = null) => _canExecute?.Invoke() ?? true;

    /// <summary>
    /// Executes the command delegate if <see cref="CanExecute"/> returns <see langword="true"/>.
    /// </summary>
    /// <param name="parameter">Ignored by this parameterless command.</param>
    public void Execute(object? parameter = null)
    {
        if (!CanExecute(parameter))
            return;

        _execute();
    }

    /// <summary>
    /// Raises <see cref="CanExecuteChanged"/> so bound controls re-query <see cref="CanExecute"/>.
    /// </summary>
    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// Strongly typed delegate command implementing <see cref="IMacCommand"/>.
/// </summary>
/// <typeparam name="T">Type of the command parameter.</typeparam>
public sealed class MacRelayCommand<T> : IMacCommand
{
    private readonly Action<T?> _execute;
    private readonly Func<T?, bool>? _canExecute;

    /// <summary>
    /// Raised when changes occur that affect whether the command should execute.
    /// </summary>
    public event EventHandler? CanExecuteChanged;

    /// <summary>
    /// Initializes a new typed relay command with <paramref name="execute"/> and an optional <paramref name="canExecute"/> predicate.
    /// </summary>
    /// <param name="execute">The delegate invoked with the converted parameter when the command executes.</param>
    /// <param name="canExecute">Optional predicate determining whether the command can execute for the given parameter. When <see langword="null"/>, any compatible parameter is executable.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="execute"/> is <see langword="null"/>.</exception>
    public MacRelayCommand(Action<T?> execute, Func<T?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    /// <summary>
    /// Determines whether this command can execute with the specified <paramref name="parameter"/>.
    /// </summary>
    /// <param name="parameter">Command parameter, which must be compatible with <typeparamref name="T"/> (or <see langword="null"/> when <typeparamref name="T"/> is nullable).</param>
    /// <returns><see langword="true"/> if <paramref name="parameter"/> is compatible and the predicate allows execution; otherwise, <see langword="false"/>.</returns>
    public bool CanExecute(object? parameter)
    {
        if (!TryConvertParameter(parameter, out T? typed))
            return false;

        return _canExecute?.Invoke(typed) ?? true;
    }

    /// <summary>
    /// Executes the command delegate with <paramref name="parameter"/> if it is compatible with <typeparamref name="T"/>
    /// and <see cref="CanExecute"/> permits execution.
    /// </summary>
    /// <param name="parameter">Command parameter passed to the delegate after type conversion.</param>
    public void Execute(object? parameter)
    {
        if (!TryConvertParameter(parameter, out T? typed))
            return;

        if (_canExecute != null && !_canExecute(typed))
            return;

        _execute(typed);
    }

    /// <summary>
    /// Raises <see cref="CanExecuteChanged"/> so bound controls re-query <see cref="CanExecute"/>.
    /// </summary>
    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    private static bool TryConvertParameter(object? parameter, out T? result)
    {
        if (parameter is T typed)
        {
            result = typed;
            return true;
        }

        if (parameter is null && default(T) is null)
        {
            result = default;
            return true;
        }

        result = default;
        return false;
    }
}

/// <summary>
/// Parameterless asynchronous delegate command implementing <see cref="IMacAsyncCommand"/>.
/// Prevents overlapping re-entrant executions by default, supports cooperative cancellation via
/// <see cref="CancellationTokenSource"/>, and safely handles exceptions during fire-and-forget
/// <see cref="ICommand.Execute"/> invocations.
/// </summary>
public sealed class MacAsyncRelayCommand : IMacAsyncCommand
{
    private readonly Func<Task>? _execute;
    private readonly Func<CancellationToken, Task>? _executeWithCancellation;
    private readonly Func<bool>? _canExecute;
    private readonly bool _allowConcurrentExecutions;
    private readonly Action<Exception>? _onException;
    private readonly object _sync = new();
    private readonly List<CancellationTokenSource> _activeCancellationSources = new();
    private int _runningCount;

    /// <summary>
    /// Raised when changes occur that affect whether the command should execute or be canceled.
    /// </summary>
    public event EventHandler? CanExecuteChanged;

    /// <summary>
    /// Raised whenever <see cref="IsRunning"/> transitions between <see langword="false"/> and <see langword="true"/>.
    /// </summary>
    public event Action<bool>? IsRunningChanged;

    /// <summary>
    /// Initializes a new asynchronous relay command using a parameterless async delegate.
    /// </summary>
    /// <param name="execute">The asynchronous delegate invoked when the command executes.</param>
    /// <param name="canExecute">Optional predicate determining whether the command can execute. When <see langword="null"/>, execution is allowed unless blocked by an active run.</param>
    /// <param name="allowConcurrentExecutions">When <see langword="true"/>, permits overlapping executions; otherwise, re-entrant invocations are ignored while running.</param>
    /// <param name="onException">Optional callback invoked when <paramref name="execute"/> throws a non-cancellation exception.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="execute"/> is <see langword="null"/>.</exception>
    public MacAsyncRelayCommand(
        Func<Task> execute,
        Func<bool>? canExecute = null,
        bool allowConcurrentExecutions = false,
        Action<Exception>? onException = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
        _allowConcurrentExecutions = allowConcurrentExecutions;
        _onException = onException;
    }

    /// <summary>
    /// Initializes a new cancellable asynchronous relay command accepting a <see cref="CancellationToken"/>.
    /// </summary>
    /// <param name="execute">The asynchronous delegate invoked with a cooperative <see cref="CancellationToken"/> when the command executes.</param>
    /// <param name="canExecute">Optional predicate determining whether the command can execute. When <see langword="null"/>, execution is allowed unless blocked by an active run.</param>
    /// <param name="allowConcurrentExecutions">When <see langword="true"/>, permits overlapping executions; otherwise, re-entrant invocations are ignored while running.</param>
    /// <param name="onException">Optional callback invoked when <paramref name="execute"/> throws a non-cancellation exception.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="execute"/> is <see langword="null"/>.</exception>
    public MacAsyncRelayCommand(
        Func<CancellationToken, Task> execute,
        Func<bool>? canExecute = null,
        bool allowConcurrentExecutions = false,
        Action<Exception>? onException = null)
    {
        _executeWithCancellation = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
        _allowConcurrentExecutions = allowConcurrentExecutions;
        _onException = onException;
    }

    /// <summary>
    /// Gets a value indicating whether one or more executions of this command are currently in progress.
    /// </summary>
    public bool IsRunning
    {
        get
        {
            lock (_sync)
                return _runningCount > 0;
        }
    }

    /// <summary>
    /// Indicates whether this command was constructed with a <see cref="CancellationToken"/> delegate.
    /// </summary>
    public bool SupportsCancellation => _executeWithCancellation != null;

    /// <summary>
    /// Gets a value indicating whether this command supports cancellation and has at least one active uncanceled execution.
    /// </summary>
    public bool CanBeCanceled
    {
        get
        {
            if (_executeWithCancellation == null)
                return false;

            lock (_sync)
            {
                for (int i = 0; i < _activeCancellationSources.Count; i++)
                {
                    if (!_activeCancellationSources[i].IsCancellationRequested)
                        return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Determines whether this command can execute in its current state.
    /// </summary>
    /// <param name="parameter">Ignored by this parameterless command.</param>
    /// <returns><see langword="true"/> if the command is not blocked by an active run and its predicate allows execution; otherwise, <see langword="false"/>.</returns>
    public bool CanExecute(object? parameter = null)
    {
        if (!_allowConcurrentExecutions && IsRunning)
            return false;

        return _canExecute?.Invoke() ?? true;
    }

    /// <summary>
    /// Triggers asynchronous execution in fire-and-forget mode for <see cref="ICommand"/> bindings,
    /// routing non-cancellation exceptions to the configured handler without faulting unobserved tasks.
    /// </summary>
    /// <param name="parameter">Ignored by this parameterless command.</param>
    public void Execute(object? parameter = null)
    {
        _ = ExecuteFireAndForgetAsync();
    }

    /// <summary>
    /// Executes the command asynchronously when <see cref="CanExecute"/> allows execution.
    /// </summary>
    /// <param name="parameter">Ignored by this parameterless command.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous command execution.</returns>
    public Task ExecuteAsync(object? parameter = null)
    {
        return ExecuteInternalAsync(swallowUnhandledExceptions: false);
    }

    /// <summary>
    /// Requests cooperative cancellation of all currently active uncanceled executions when <see cref="SupportsCancellation"/> is <see langword="true"/>.
    /// </summary>
    public void Cancel()
    {
        if (_executeWithCancellation == null)
            return;

        CancellationTokenSource[]? snapshot = null;
        lock (_sync)
        {
            if (_activeCancellationSources.Count > 0)
                snapshot = _activeCancellationSources.ToArray();
        }

        if (snapshot == null)
            return;

        bool anyCanceled = false;
        for (int i = 0; i < snapshot.Length; i++)
        {
            try
            {
                if (!snapshot[i].IsCancellationRequested)
                {
                    snapshot[i].Cancel();
                    anyCanceled = true;
                }
            }
            catch (ObjectDisposedException)
            {
                // Execution completed concurrently before cancellation ran.
            }
        }

        if (anyCanceled)
            NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Raises <see cref="CanExecuteChanged"/> so bound controls re-query <see cref="CanExecute"/>.
    /// </summary>
    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    private async Task ExecuteFireAndForgetAsync()
    {
        try
        {
            await ExecuteInternalAsync(swallowUnhandledExceptions: true);
        }
        catch
        {
            // Defensive catch to guarantee fire-and-forget ICommand.Execute never faults unobserved.
        }
    }

    private async Task ExecuteInternalAsync(bool swallowUnhandledExceptions)
    {
        if (!_allowConcurrentExecutions && IsRunning)
            return;

        if (_canExecute != null && !_canExecute())
            return;

        CancellationTokenSource? cts = null;
        bool becameRunning;

        lock (_sync)
        {
            if (!_allowConcurrentExecutions && _runningCount > 0)
                return;

            _runningCount++;
            becameRunning = _runningCount == 1;
            if (_executeWithCancellation != null)
            {
                cts = new CancellationTokenSource();
                _activeCancellationSources.Add(cts);
            }
        }

        Exception? capturedException = null;
        try
        {
            if (becameRunning)
                IsRunningChanged?.Invoke(true);
            if (becameRunning || !_allowConcurrentExecutions || cts != null)
                NotifyCanExecuteChanged();

            Task? executionTask = _executeWithCancellation != null
                ? _executeWithCancellation(cts!.Token)
                : _execute!();

            if (executionTask != null)
                await executionTask;
        }
        catch (OperationCanceledException)
        {
            // Cooperative cancellation is expected and completes cleanly.
        }
        catch (Exception ex)
        {
            capturedException = ex;
        }
        finally
        {
            bool becameIdle;
            lock (_sync)
            {
                if (cts != null)
                    _activeCancellationSources.Remove(cts);
                _runningCount--;
                becameIdle = _runningCount == 0;
            }

            cts?.Dispose();

            if (becameIdle)
                IsRunningChanged?.Invoke(false);
            if (becameIdle || !_allowConcurrentExecutions || cts != null)
                NotifyCanExecuteChanged();
        }

        if (capturedException != null)
        {
            if (_onException != null)
            {
                _onException(capturedException);
            }
            else if (!swallowUnhandledExceptions)
            {
                ExceptionDispatchInfo.Capture(capturedException).Throw();
            }
        }
    }
}

/// <summary>
/// Strongly typed asynchronous delegate command implementing <see cref="IMacAsyncCommand"/>.
/// Prevents overlapping re-entrant executions by default, supports cooperative cancellation via
/// <see cref="CancellationTokenSource"/>, and safely handles exceptions during fire-and-forget
/// <see cref="ICommand.Execute"/> invocations.
/// </summary>
/// <typeparam name="T">Type of the command parameter.</typeparam>
public sealed class MacAsyncRelayCommand<T> : IMacAsyncCommand
{
    private readonly Func<T?, Task>? _execute;
    private readonly Func<T?, CancellationToken, Task>? _executeWithCancellation;
    private readonly Func<T?, bool>? _canExecute;
    private readonly bool _allowConcurrentExecutions;
    private readonly Action<Exception>? _onException;
    private readonly object _sync = new();
    private readonly List<CancellationTokenSource> _activeCancellationSources = new();
    private int _runningCount;

    /// <summary>
    /// Raised when changes occur that affect whether the command should execute or be canceled.
    /// </summary>
    public event EventHandler? CanExecuteChanged;

    /// <summary>
    /// Raised whenever <see cref="IsRunning"/> transitions between <see langword="false"/> and <see langword="true"/>.
    /// </summary>
    public event Action<bool>? IsRunningChanged;

    /// <summary>
    /// Initializes a new typed asynchronous relay command.
    /// </summary>
    /// <param name="execute">The asynchronous delegate invoked with the converted parameter when the command executes.</param>
    /// <param name="canExecute">Optional predicate determining whether the command can execute for the given parameter.</param>
    /// <param name="allowConcurrentExecutions">When <see langword="true"/>, permits overlapping executions; otherwise, re-entrant invocations are ignored while running.</param>
    /// <param name="onException">Optional callback invoked when <paramref name="execute"/> throws a non-cancellation exception.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="execute"/> is <see langword="null"/>.</exception>
    public MacAsyncRelayCommand(
        Func<T?, Task> execute,
        Func<T?, bool>? canExecute = null,
        bool allowConcurrentExecutions = false,
        Action<Exception>? onException = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
        _allowConcurrentExecutions = allowConcurrentExecutions;
        _onException = onException;
    }

    /// <summary>
    /// Initializes a new cancellable typed asynchronous relay command accepting a <see cref="CancellationToken"/>.
    /// </summary>
    /// <param name="execute">The asynchronous delegate invoked with the converted parameter and a cooperative <see cref="CancellationToken"/>.</param>
    /// <param name="canExecute">Optional predicate determining whether the command can execute for the given parameter.</param>
    /// <param name="allowConcurrentExecutions">When <see langword="true"/>, permits overlapping executions; otherwise, re-entrant invocations are ignored while running.</param>
    /// <param name="onException">Optional callback invoked when <paramref name="execute"/> throws a non-cancellation exception.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="execute"/> is <see langword="null"/>.</exception>
    public MacAsyncRelayCommand(
        Func<T?, CancellationToken, Task> execute,
        Func<T?, bool>? canExecute = null,
        bool allowConcurrentExecutions = false,
        Action<Exception>? onException = null)
    {
        _executeWithCancellation = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
        _allowConcurrentExecutions = allowConcurrentExecutions;
        _onException = onException;
    }

    /// <summary>
    /// Gets a value indicating whether one or more executions of this command are currently in progress.
    /// </summary>
    public bool IsRunning
    {
        get
        {
            lock (_sync)
                return _runningCount > 0;
        }
    }

    /// <summary>
    /// Indicates whether this command was constructed with a <see cref="CancellationToken"/> delegate.
    /// </summary>
    public bool SupportsCancellation => _executeWithCancellation != null;

    /// <summary>
    /// Gets a value indicating whether this command supports cancellation and has at least one active uncanceled execution.
    /// </summary>
    public bool CanBeCanceled
    {
        get
        {
            if (_executeWithCancellation == null)
                return false;

            lock (_sync)
            {
                for (int i = 0; i < _activeCancellationSources.Count; i++)
                {
                    if (!_activeCancellationSources[i].IsCancellationRequested)
                        return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Determines whether this command can execute with the specified <paramref name="parameter"/>.
    /// </summary>
    /// <param name="parameter">Command parameter, which must be compatible with <typeparamref name="T"/> (or <see langword="null"/> when <typeparamref name="T"/> is nullable).</param>
    /// <returns><see langword="true"/> if the command is not blocked by an active run, <paramref name="parameter"/> is compatible, and the predicate allows execution; otherwise, <see langword="false"/>.</returns>
    public bool CanExecute(object? parameter = null)
    {
        if (!_allowConcurrentExecutions && IsRunning)
            return false;

        if (!TryConvertParameter(parameter, out T? typed))
            return false;

        return _canExecute?.Invoke(typed) ?? true;
    }

    /// <summary>
    /// Triggers asynchronous execution in fire-and-forget mode for <see cref="ICommand"/> bindings,
    /// routing non-cancellation exceptions to the configured handler without faulting unobserved tasks.
    /// </summary>
    /// <param name="parameter">Command parameter passed to the delegate after type conversion.</param>
    public void Execute(object? parameter = null)
    {
        _ = ExecuteFireAndForgetAsync(parameter);
    }

    /// <summary>
    /// Executes the command asynchronously with <paramref name="parameter"/> when <see cref="CanExecute"/> allows execution.
    /// </summary>
    /// <param name="parameter">Command parameter passed to the asynchronous delegate after type conversion.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous command execution.</returns>
    public Task ExecuteAsync(object? parameter = null)
    {
        return ExecuteInternalAsync(parameter, swallowUnhandledExceptions: false);
    }

    /// <summary>
    /// Requests cooperative cancellation of all currently active uncanceled executions when <see cref="SupportsCancellation"/> is <see langword="true"/>.
    /// </summary>
    public void Cancel()
    {
        if (_executeWithCancellation == null)
            return;

        CancellationTokenSource[]? snapshot = null;
        lock (_sync)
        {
            if (_activeCancellationSources.Count > 0)
                snapshot = _activeCancellationSources.ToArray();
        }

        if (snapshot == null)
            return;

        bool anyCanceled = false;
        for (int i = 0; i < snapshot.Length; i++)
        {
            try
            {
                if (!snapshot[i].IsCancellationRequested)
                {
                    snapshot[i].Cancel();
                    anyCanceled = true;
                }
            }
            catch (ObjectDisposedException)
            {
                // Execution completed concurrently before cancellation ran.
            }
        }

        if (anyCanceled)
            NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Raises <see cref="CanExecuteChanged"/> so bound controls re-query <see cref="CanExecute"/>.
    /// </summary>
    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    private async Task ExecuteFireAndForgetAsync(object? parameter)
    {
        try
        {
            await ExecuteInternalAsync(parameter, swallowUnhandledExceptions: true);
        }
        catch
        {
            // Defensive catch to guarantee fire-and-forget ICommand.Execute never faults unobserved.
        }
    }

    private async Task ExecuteInternalAsync(object? parameter, bool swallowUnhandledExceptions)
    {
        if (!_allowConcurrentExecutions && IsRunning)
            return;

        if (!TryConvertParameter(parameter, out T? typed))
            return;

        if (_canExecute != null && !_canExecute(typed))
            return;

        CancellationTokenSource? cts = null;
        bool becameRunning;

        lock (_sync)
        {
            if (!_allowConcurrentExecutions && _runningCount > 0)
                return;

            _runningCount++;
            becameRunning = _runningCount == 1;
            if (_executeWithCancellation != null)
            {
                cts = new CancellationTokenSource();
                _activeCancellationSources.Add(cts);
            }
        }

        Exception? capturedException = null;
        try
        {
            if (becameRunning)
                IsRunningChanged?.Invoke(true);
            if (becameRunning || !_allowConcurrentExecutions || cts != null)
                NotifyCanExecuteChanged();

            Task? executionTask = _executeWithCancellation != null
                ? _executeWithCancellation(typed, cts!.Token)
                : _execute!(typed);

            if (executionTask != null)
                await executionTask;
        }
        catch (OperationCanceledException)
        {
            // Cooperative cancellation is expected and completes cleanly.
        }
        catch (Exception ex)
        {
            capturedException = ex;
        }
        finally
        {
            bool becameIdle;
            lock (_sync)
            {
                if (cts != null)
                    _activeCancellationSources.Remove(cts);
                _runningCount--;
                becameIdle = _runningCount == 0;
            }

            cts?.Dispose();

            if (becameIdle)
                IsRunningChanged?.Invoke(false);
            if (becameIdle || !_allowConcurrentExecutions || cts != null)
                NotifyCanExecuteChanged();
        }

        if (capturedException != null)
        {
            if (_onException != null)
            {
                _onException(capturedException);
            }
            else if (!swallowUnhandledExceptions)
            {
                ExceptionDispatchInfo.Capture(capturedException).Throw();
            }
        }
    }

    private static bool TryConvertParameter(object? parameter, out T? result)
    {
        if (parameter is T typed)
        {
            result = typed;
            return true;
        }

        if (parameter is null && default(T) is null)
        {
            result = default;
            return true;
        }

        result = default;
        return false;
    }
}

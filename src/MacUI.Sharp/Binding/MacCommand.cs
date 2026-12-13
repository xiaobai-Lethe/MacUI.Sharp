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
/// Parameterless delegate command implementing <see cref="IMacCommand"/>.
/// </summary>
public sealed class MacRelayCommand : IMacCommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;

    /// <summary>
    /// Initializes a new relay command with <paramref name="execute"/> and an optional <paramref name="canExecute"/> predicate.
    /// </summary>
    public MacRelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    /// <inheritdoc />
    public bool CanExecute(object? parameter = null) => _canExecute?.Invoke() ?? true;

    /// <inheritdoc />
    public void Execute(object? parameter = null)
    {
        if (!CanExecute(parameter))
            return;

        _execute();
    }

    /// <inheritdoc />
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

    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;

    /// <summary>
    /// Initializes a new typed relay command with <paramref name="execute"/> and an optional <paramref name="canExecute"/> predicate.
    /// </summary>
    public MacRelayCommand(Action<T?> execute, Func<T?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    /// <inheritdoc />
    public bool CanExecute(object? parameter)
    {
        if (!TryConvertParameter(parameter, out T? typed))
            return false;

        return _canExecute?.Invoke(typed) ?? true;
    }

    /// <inheritdoc />
    public void Execute(object? parameter)
    {
        if (!TryConvertParameter(parameter, out T? typed))
            return;

        if (_canExecute != null && !_canExecute(typed))
            return;

        _execute(typed);
    }

    /// <inheritdoc />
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

using System.Windows.Input;
using MacUI.Sharp.Binding;

namespace MacUI.Sharp.Core;

/// <summary>
/// Represents a reversible application-level command that can be executed, undone,
/// and optionally coalesced with a subsequent compatible action.
/// </summary>
public interface IMacUndoableAction
{
    /// <summary>
    /// Human-readable description of this action (for example, <c>"Move Layer"</c> or <c>"Adjust Opacity"</c>),
    /// suitable for displaying in Edit menu Undo/Redo labels and history dropdowns.
    /// </summary>
    string Description { get; }

    /// <summary>
    /// Applies (or reapplies during Redo) the state change represented by this action.
    /// </summary>
    void Execute();

    /// <summary>
    /// Reverts the state change previously applied by <see cref="Execute"/>.
    /// </summary>
    void Undo();

    /// <summary>
    /// Attempts to absorb <paramref name="next"/> into this action so continuous edits
    /// (such as slider drags or typing bursts) coalesce into a single undo step.
    /// </summary>
    /// <param name="next">The immediately following action that was just applied.</param>
    /// <returns>
    /// <see langword="true"/> if <paramref name="next"/> was merged into this action and should not be
    /// pushed as a separate history entry; otherwise, <see langword="false"/>.
    /// </returns>
    bool TryMerge(IMacUndoableAction next);
}

/// <summary>
/// Delegate-backed <see cref="IMacUndoableAction"/> implementation wrapping explicit
/// execute, undo, and optional merge callbacks.
/// </summary>
public sealed class MacDelegateUndoAction : IMacUndoableAction
{
    private readonly Action _execute;
    private readonly Action _undo;
    private readonly Func<IMacUndoableAction, bool>? _tryMerge;

    /// <summary>
    /// Initializes a new delegate-based undoable action.
    /// </summary>
    /// <param name="description">Human-readable description of the action.</param>
    /// <param name="execute">Callback invoked to execute or redo the action.</param>
    /// <param name="undo">Callback invoked to undo the action.</param>
    /// <param name="tryMerge">Optional callback invoked to coalesce a subsequent action into this action.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="description"/>, <paramref name="execute"/>, or <paramref name="undo"/> is <see langword="null"/>.</exception>
    public MacDelegateUndoAction(
        string description,
        Action execute,
        Action undo,
        Func<IMacUndoableAction, bool>? tryMerge = null)
    {
        Description = description ?? throw new ArgumentNullException(nameof(description));
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _undo = undo ?? throw new ArgumentNullException(nameof(undo));
        _tryMerge = tryMerge;
    }

    /// <summary>
    /// Gets the human-readable description of this action.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Invokes the configured execute callback to apply or reapply this action.
    /// </summary>
    public void Execute() => _execute();

    /// <summary>
    /// Invokes the configured undo callback to revert this action.
    /// </summary>
    public void Undo() => _undo();

    /// <summary>
    /// Invokes the optional merge callback to attempt coalescing <paramref name="next"/> into this action.
    /// </summary>
    /// <param name="next">The immediately following action that was just applied.</param>
    /// <returns><see langword="true"/> if a merge callback was configured and merged <paramref name="next"/>; otherwise, <see langword="false"/>.</returns>
    public bool TryMerge(IMacUndoableAction next)
    {
        if (next == null || _tryMerge == null)
            return false;

        return _tryMerge(next);
    }
}

/// <summary>
/// Atomic composite <see cref="IMacUndoableAction"/> grouping multiple child actions into a single
/// undo/redo step. Executes child actions forward (<c>[0..n-1]</c>) and undoes them in strict
/// reverse order (<c>[n-1..0]</c>).
/// </summary>
public sealed class MacCompositeUndoAction : IMacUndoableAction
{
    private readonly IMacUndoableAction[] _actions;

    /// <summary>
    /// Initializes a new composite undoable action from a sequence of child actions.
    /// </summary>
    /// <param name="description">Human-readable description of the composite operation.</param>
    /// <param name="actions">Ordered sequence of child actions to execute forward and undo in reverse.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="description"/> or <paramref name="actions"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="actions"/> contains a <see langword="null"/> element.</exception>
    public MacCompositeUndoAction(string description, IEnumerable<IMacUndoableAction> actions)
    {
        Description = description ?? throw new ArgumentNullException(nameof(description));
        if (actions == null)
            throw new ArgumentNullException(nameof(actions));

        var copy = new List<IMacUndoableAction>();
        foreach (IMacUndoableAction action in actions)
        {
            if (action == null)
                throw new ArgumentException("Composite undo action cannot contain null child actions.", nameof(actions));

            copy.Add(action);
        }

        _actions = copy.Count == 0 ? Array.Empty<IMacUndoableAction>() : copy.ToArray();
        Actions = Array.AsReadOnly(_actions);
    }

    /// <summary>
    /// Initializes a new composite undoable action from an array of child actions.
    /// </summary>
    /// <param name="description">Human-readable description of the composite operation.</param>
    /// <param name="actions">Ordered child actions to execute forward and undo in reverse.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="description"/> or <paramref name="actions"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="actions"/> contains a <see langword="null"/> element.</exception>
    public MacCompositeUndoAction(string description, params IMacUndoableAction[] actions)
    {
        Description = description ?? throw new ArgumentNullException(nameof(description));
        if (actions == null)
            throw new ArgumentNullException(nameof(actions));

        if (actions.Length == 0)
        {
            _actions = Array.Empty<IMacUndoableAction>();
        }
        else
        {
            var copy = new IMacUndoableAction[actions.Length];
            for (int i = 0; i < actions.Length; i++)
            {
                copy[i] = actions[i] ?? throw new ArgumentException("Composite undo action cannot contain null child actions.", nameof(actions));
            }

            _actions = copy;
        }

        Actions = Array.AsReadOnly(_actions);
    }

    private MacCompositeUndoAction(IMacUndoableAction[] ownedActions, string description)
    {
        Description = description;
        _actions = ownedActions;
        Actions = Array.AsReadOnly(_actions);
    }

    internal static MacCompositeUndoAction CreateInternal(string description, IMacUndoableAction[] ownedActions) =>
        new(ownedActions, description);

    /// <summary>
    /// Gets the human-readable description of this composite action.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Read-only list of child actions in forward execution order.
    /// </summary>
    public IReadOnlyList<IMacUndoableAction> Actions { get; }

    /// <summary>
    /// Number of child actions grouped within this composite action.
    /// </summary>
    public int Count => _actions.Length;

    /// <summary>
    /// Executes all child actions in forward order, rolling back previously executed children in reverse order if an exception occurs.
    /// </summary>
    public void Execute()
    {
        for (int i = 0; i < _actions.Length; i++)
        {
            try
            {
                _actions[i].Execute();
            }
            catch
            {
                for (int rollback = i - 1; rollback >= 0; rollback--)
                {
                    try
                    {
                        _actions[rollback].Undo();
                    }
                    catch
                    {
                        // Best-effort rollback so the original execution failure is preserved.
                    }
                }

                throw;
            }
        }
    }

    /// <summary>
    /// Undoes all child actions in strict reverse order, restoring previously undone children in forward order if an exception occurs.
    /// </summary>
    public void Undo()
    {
        for (int i = _actions.Length - 1; i >= 0; i--)
        {
            try
            {
                _actions[i].Undo();
            }
            catch
            {
                for (int restore = i + 1; restore < _actions.Length; restore++)
                {
                    try
                    {
                        _actions[restore].Execute();
                    }
                    catch
                    {
                        // Best-effort restoration so the original undo failure is preserved.
                    }
                }

                throw;
            }
        }
    }

    /// <summary>
    /// Composite actions do not coalesce with subsequent actions and always return <see langword="false"/>.
    /// </summary>
    /// <param name="next">The immediately following action.</param>
    /// <returns>Always <see langword="false"/>.</returns>
    public bool TryMerge(IMacUndoableAction next) => false;
}

/// <summary>
/// Command-based application-level undo/redo history manager supporting bounded depth,
/// action coalescing, nested transactional grouping with rollback cancellation, re-entrancy guards,
/// and bindable <see cref="ICommand"/> endpoints (<see cref="UndoCommand"/> and <see cref="RedoCommand"/>).
/// </summary>
public sealed class MacUndoHistory
{
    private readonly LinkedList<IMacUndoableAction> _undoStack = new();
    private readonly LinkedList<IMacUndoableAction> _redoStack = new();
    private readonly Stack<TransactionFrame> _transactions = new();
    private readonly MacRelayCommand _undoCommand;
    private readonly MacRelayCommand _redoCommand;

    private int _maxDepth;
    private bool _isExecutingHistory;

    /// <summary>
    /// Initializes a new undo/redo history manager with the default maximum depth of 100 entries.
    /// </summary>
    public MacUndoHistory()
        : this(100)
    {
    }

    /// <summary>
    /// Initializes a new undo/redo history manager with the specified maximum undo depth.
    /// </summary>
    /// <param name="maxDepth">Maximum number of history entries retained (must be at least 1).</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxDepth"/> is less than <c>1</c>.</exception>
    public MacUndoHistory(int maxDepth)
    {
        if (maxDepth < 1)
            throw new ArgumentOutOfRangeException(nameof(maxDepth), "MaxDepth must be at least 1.");

        _maxDepth = maxDepth;
        _undoCommand = new MacRelayCommand(() => _ = Undo(), () => CanUndo);
        _redoCommand = new MacRelayCommand(() => _ = Redo(), () => CanRedo);
    }

    /// <summary>
    /// Raised whenever the committed undo or redo history changes.
    /// </summary>
    public event Action? HistoryChanged;

    /// <summary>
    /// Maximum number of entries retained in the history stacks (defaults to 100).
    /// Reducing this value immediately trims the oldest entries when exceeded.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when assigned a value less than <c>1</c>.</exception>
    public int MaxDepth
    {
        get => _maxDepth;
        set
        {
            if (value < 1)
                throw new ArgumentOutOfRangeException(nameof(value), "MaxDepth must be at least 1.");

            if (_maxDepth == value)
                return;

            _maxDepth = value;
            bool trimmedUndo = TrimToMaxDepth(_undoStack);
            bool trimmedRedo = TrimToMaxDepth(_redoStack);

            if (trimmedUndo || trimmedRedo)
                NotifyHistoryChanged();
        }
    }

    /// <summary>
    /// Gets a value indicating whether an undo operation can currently be performed.
    /// </summary>
    public bool CanUndo => !IsInTransaction && !IsExecutingHistory && _undoStack.Count > 0;

    /// <summary>
    /// Gets a value indicating whether a redo operation can currently be performed.
    /// </summary>
    public bool CanRedo => !IsInTransaction && !IsExecutingHistory && _redoStack.Count > 0;

    /// <summary>
    /// Gets the number of actions currently stored on the undo stack.
    /// </summary>
    public int UndoCount => _undoStack.Count;

    /// <summary>
    /// Gets the number of actions currently stored on the redo stack.
    /// </summary>
    public int RedoCount => _redoStack.Count;

    /// <summary>
    /// Gets the description of the next action to be undone, or <see langword="null"/> if the undo stack is empty.
    /// </summary>
    public string? NextUndoDescription => _undoStack.Last?.Value.Description;

    /// <summary>
    /// Gets the description of the next action to be redone, or <see langword="null"/> if the redo stack is empty.
    /// </summary>
    public string? NextRedoDescription => _redoStack.Last?.Value.Description;

    /// <summary>
    /// Gets a value indicating whether one or more transactions started by <see cref="BeginTransaction"/> are active.
    /// </summary>
    public bool IsInTransaction => _transactions.Count > 0;

    /// <summary>
    /// Gets a value indicating whether the history manager is currently executing an <see cref="Undo"/>,
    /// <see cref="Redo"/>, or <see cref="CancelTransaction"/> rollback.
    /// </summary>
    public bool IsExecutingHistory => _isExecutingHistory;

    /// <summary>
    /// Bindable <see cref="ICommand"/> invoking <see cref="Undo"/> and automatically raising
    /// <see cref="ICommand.CanExecuteChanged"/> whenever history state changes.
    /// </summary>
    public ICommand UndoCommand => _undoCommand;

    /// <summary>
    /// Bindable <see cref="ICommand"/> invoking <see cref="Redo"/> and automatically raising
    /// <see cref="ICommand.CanExecuteChanged"/> whenever history state changes.
    /// </summary>
    public ICommand RedoCommand => _redoCommand;

    /// <summary>
    /// Executes <paramref name="action"/> and records it onto the history stack (or current transaction).
    /// Outside of a transaction, attempts to coalesce into the top undo entry via
    /// <see cref="IMacUndoableAction.TryMerge"/>, clears the redo stack, trims to <see cref="MaxDepth"/>,
    /// and raises <see cref="HistoryChanged"/>.
    /// </summary>
    /// <param name="action">The reversible action to execute and record.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="action"/> is <see langword="null"/>.</exception>
    public void ExecuteAndPush(IMacUndoableAction action)
    {
        if (action == null)
            throw new ArgumentNullException(nameof(action));

        if (_isExecutingHistory)
            return;

        action.Execute();
        RecordExecutedAction(action);
    }

    /// <summary>
    /// Creates a <see cref="MacDelegateUndoAction"/>, executes it, and pushes it onto the history stack.
    /// </summary>
    /// <param name="description">Human-readable description of the action.</param>
    /// <param name="execute">Callback invoked to execute or redo the action.</param>
    /// <param name="undo">Callback invoked to undo the action.</param>
    /// <param name="tryMerge">Optional callback invoked to coalesce a subsequent action into this action.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="description"/>, <paramref name="execute"/>, or <paramref name="undo"/> is <see langword="null"/>.</exception>
    public void ExecuteAndPush(
        string description,
        Action execute,
        Action undo,
        Func<IMacUndoableAction, bool>? tryMerge = null) =>
        ExecuteAndPush(new MacDelegateUndoAction(description, execute, undo, tryMerge));

    /// <summary>
    /// Records an <paramref name="action"/> whose mutation has already been applied by a UI control,
    /// without invoking <see cref="IMacUndoableAction.Execute"/> again.
    /// Re-entrant calls made while <see cref="IsExecutingHistory"/> is <see langword="true"/> are safely ignored.
    /// </summary>
    /// <param name="action">The already-executed reversible action to record.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="action"/> is <see langword="null"/>.</exception>
    public void PushExecuted(IMacUndoableAction action)
    {
        if (action == null)
            throw new ArgumentNullException(nameof(action));

        if (_isExecutingHistory)
            return;

        RecordExecutedAction(action);
    }

    /// <summary>
    /// Creates a <see cref="MacDelegateUndoAction"/> for a mutation already applied by a UI control
    /// and records it without re-invoking <paramref name="execute"/>.
    /// </summary>
    /// <param name="description">Human-readable description of the action.</param>
    /// <param name="execute">Callback invoked later if this action is redone.</param>
    /// <param name="undo">Callback invoked to undo the already-applied mutation.</param>
    /// <param name="tryMerge">Optional callback invoked to coalesce a subsequent action into this action.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="description"/>, <paramref name="execute"/>, or <paramref name="undo"/> is <see langword="null"/>.</exception>
    public void PushExecuted(
        string description,
        Action execute,
        Action undo,
        Func<IMacUndoableAction, bool>? tryMerge = null) =>
        PushExecuted(new MacDelegateUndoAction(description, execute, undo, tryMerge));

    /// <summary>
    /// Undoes the most recent action on the undo stack, moves it onto the redo stack,
    /// and raises <see cref="HistoryChanged"/>.
    /// </summary>
    /// <returns><see langword="true"/> if an action was undone; otherwise, <see langword="false"/>.</returns>
    public bool Undo()
    {
        if (!CanUndo || _undoStack.Last is not { } topNode)
            return false;

        IMacUndoableAction action = topNode.Value;
        _isExecutingHistory = true;
        try
        {
            action.Undo();
        }
        finally
        {
            _isExecutingHistory = false;
        }

        if (topNode.List == _undoStack)
        {
            _undoStack.Remove(topNode);
            PushBounded(_redoStack, action);
            NotifyHistoryChanged();
        }

        return true;
    }

    /// <summary>
    /// Re-executes the most recently undone action on the redo stack, moves it back onto the undo stack,
    /// and raises <see cref="HistoryChanged"/>.
    /// </summary>
    /// <returns><see langword="true"/> if an action was redone; otherwise, <see langword="false"/>.</returns>
    public bool Redo()
    {
        if (!CanRedo || _redoStack.Last is not { } topNode)
            return false;

        IMacUndoableAction action = topNode.Value;
        _isExecutingHistory = true;
        try
        {
            action.Execute();
        }
        finally
        {
            _isExecutingHistory = false;
        }

        if (topNode.List == _redoStack)
        {
            _redoStack.Remove(topNode);
            PushBounded(_undoStack, action);
            NotifyHistoryChanged();
        }

        return true;
    }

    /// <summary>
    /// Begins an undo transaction that groups all subsequently recorded actions into a single
    /// <see cref="MacCompositeUndoAction"/> committed when the returned scope is disposed.
    /// Supports arbitrary nesting; nested transactions fold into their parent transaction on dispose.
    /// Call <see cref="CancelTransaction"/> before disposing to roll back and discard partial changes.
    /// </summary>
    /// <param name="description">Human-readable description assigned to the committed composite action.</param>
    /// <returns>An <see cref="IDisposable"/> scope that commits the transaction upon disposal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="description"/> is <see langword="null"/>.</exception>
    public IDisposable BeginTransaction(string description)
    {
        if (description == null)
            throw new ArgumentNullException(nameof(description));

        if (_isExecutingHistory)
            return NoOpDisposable.Instance;

        bool wasInTransaction = _transactions.Count > 0;
        var frame = new TransactionFrame(description);
        _transactions.Push(frame);

        if (!wasInTransaction && (_undoStack.Count > 0 || _redoStack.Count > 0))
            NotifyCommandStatesChanged();

        return new TransactionScope(this, frame);
    }

    /// <summary>
    /// Cancels the currently active (innermost) transaction, undoing all actions recorded within it
    /// in strict reverse order and discarding them so disposing its scope becomes a no-op.
    /// </summary>
    public void CancelTransaction()
    {
        if (_transactions.Count == 0)
            return;

        TransactionFrame frame = _transactions.Pop();
        frame.IsCompleted = true;

        bool exitedAllTransactions = _transactions.Count == 0;

        if (frame.Actions.Count > 0)
        {
            bool previousExecuting = _isExecutingHistory;
            _isExecutingHistory = true;
            try
            {
                for (int i = frame.Actions.Count - 1; i >= 0; i--)
                {
                    frame.Actions[i].Undo();
                }
            }
            finally
            {
                _isExecutingHistory = previousExecuting;
                if (exitedAllTransactions && (_undoStack.Count > 0 || _redoStack.Count > 0))
                    NotifyCommandStatesChanged();
            }
        }
        else if (exitedAllTransactions && (_undoStack.Count > 0 || _redoStack.Count > 0))
        {
            NotifyCommandStatesChanged();
        }
    }

    /// <summary>
    /// Clears both the undo and redo history stacks and discards any open transactions.
    /// </summary>
    public void Clear()
    {
        bool hadState = _undoStack.Count > 0 || _redoStack.Count > 0 || _transactions.Count > 0;
        _undoStack.Clear();
        _redoStack.Clear();

        while (_transactions.Count > 0)
        {
            TransactionFrame frame = _transactions.Pop();
            frame.IsCompleted = true;
        }

        if (hadState)
            NotifyHistoryChanged();
    }

    /// <summary>
    /// Returns an immutable snapshot of undo action descriptions ordered from most recent to oldest.
    /// </summary>
    /// <returns>A read-only list of undo action descriptions in top-down stack order.</returns>
    public IReadOnlyList<string> GetUndoDescriptions() => CopyDescriptionsTopDown(_undoStack);

    /// <summary>
    /// Returns an immutable snapshot of redo action descriptions ordered from next-to-redo to furthest.
    /// </summary>
    /// <returns>A read-only list of redo action descriptions in top-down stack order.</returns>
    public IReadOnlyList<string> GetRedoDescriptions() => CopyDescriptionsTopDown(_redoStack);

    private void RecordExecutedAction(IMacUndoableAction action)
    {
        if (_transactions.Count > 0)
        {
            _transactions.Peek().Actions.Add(action);
            return;
        }

        if (_undoStack.Last is { } topNode && topNode.Value.TryMerge(action))
        {
            _redoStack.Clear();
            TrimToMaxDepth(_undoStack);
            NotifyHistoryChanged();
            return;
        }

        _redoStack.Clear();
        PushBounded(_undoStack, action);
        NotifyHistoryChanged();
    }

    private void CommitTransaction(TransactionFrame frame)
    {
        if (frame.IsCompleted)
            return;

        if (!_transactions.Contains(frame))
        {
            frame.IsCompleted = true;
            return;
        }

        List<TransactionFrame>? unclosedInnerFrames = null;
        while (_transactions.Count > 0 && !ReferenceEquals(_transactions.Peek(), frame))
        {
            TransactionFrame inner = _transactions.Pop();
            inner.IsCompleted = true;
            unclosedInnerFrames ??= new List<TransactionFrame>();
            unclosedInnerFrames.Add(inner);
        }

        if (_transactions.Count > 0 && ReferenceEquals(_transactions.Peek(), frame))
            _transactions.Pop();

        frame.IsCompleted = true;

        if (unclosedInnerFrames != null)
        {
            for (int i = unclosedInnerFrames.Count - 1; i >= 0; i--)
            {
                List<IMacUndoableAction> innerActions = unclosedInnerFrames[i].Actions;
                if (innerActions.Count > 0)
                    frame.Actions.AddRange(innerActions);
            }
        }

        if (_transactions.Count > 0)
        {
            if (frame.Actions.Count > 0)
                _transactions.Peek().Actions.AddRange(frame.Actions);

            return;
        }

        if (frame.Actions.Count > 0)
        {
            MacCompositeUndoAction composite = MacCompositeUndoAction.CreateInternal(
                frame.Description,
                frame.Actions.ToArray());

            _redoStack.Clear();
            PushBounded(_undoStack, composite);
            NotifyHistoryChanged();
        }
        else if (_undoStack.Count > 0 || _redoStack.Count > 0)
        {
            NotifyCommandStatesChanged();
        }
    }

    private void PushBounded(LinkedList<IMacUndoableAction> stack, IMacUndoableAction action)
    {
        stack.AddLast(action);
        TrimToMaxDepth(stack);
    }

    private bool TrimToMaxDepth(LinkedList<IMacUndoableAction> stack)
    {
        bool trimmed = false;
        while (stack.Count > _maxDepth)
        {
            stack.RemoveFirst();
            trimmed = true;
        }

        return trimmed;
    }

    private void NotifyCommandStatesChanged()
    {
        _undoCommand.NotifyCanExecuteChanged();
        _redoCommand.NotifyCanExecuteChanged();
    }

    private void NotifyHistoryChanged()
    {
        NotifyCommandStatesChanged();
        HistoryChanged?.Invoke();
    }

    private static IReadOnlyList<string> CopyDescriptionsTopDown(LinkedList<IMacUndoableAction> stack)
    {
        if (stack.Count == 0)
            return Array.Empty<string>();

        var descriptions = new string[stack.Count];
        int index = 0;
        for (LinkedListNode<IMacUndoableAction>? node = stack.Last; node != null; node = node.Previous)
        {
            descriptions[index++] = node.Value.Description;
        }

        return Array.AsReadOnly(descriptions);
    }

    private sealed class TransactionFrame
    {
        public TransactionFrame(string description)
        {
            Description = description;
        }

        public string Description { get; }

        public List<IMacUndoableAction> Actions { get; } = new();

        public bool IsCompleted { get; set; }
    }

    private sealed class TransactionScope : IDisposable
    {
        private readonly MacUndoHistory _owner;
        private readonly TransactionFrame _frame;

        public TransactionScope(MacUndoHistory owner, TransactionFrame frame)
        {
            _owner = owner;
            _frame = frame;
        }

        public void Dispose() => _owner.CommitTransaction(_frame);
    }

    private sealed class NoOpDisposable : IDisposable
    {
        public static readonly NoOpDisposable Instance = new();

        private NoOpDisposable()
        {
        }

        public void Dispose()
        {
        }
    }
}

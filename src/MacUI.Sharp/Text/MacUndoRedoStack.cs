namespace MacUI.Sharp.Text;

/// <summary>
/// Bounded history stack supporting deterministic Undo and Redo transitions for text editors and document state.
/// </summary>
/// <typeparam name="T">Snapshot type captured on each state transition.</typeparam>
public sealed class MacUndoRedoStack<T>
{
    private readonly LinkedList<T> _undoStack = new();
    private readonly LinkedList<T> _redoStack = new();

    /// <summary>
    /// Initializes a new undo/redo stack with the specified maximum history depth.
    /// </summary>
    /// <param name="maxCapacity">Maximum number of snapshots retained per stack (must be at least 1).</param>
    public MacUndoRedoStack(int maxCapacity = 100)
    {
        if (maxCapacity < 1)
            throw new ArgumentOutOfRangeException(nameof(maxCapacity), "MaxCapacity must be at least 1.");

        MaxCapacity = maxCapacity;
    }

    /// <summary>
    /// Maximum number of snapshots retained in history before evicting the oldest entry.
    /// </summary>
    public int MaxCapacity { get; }

    /// <summary>
    /// Returns <see langword="true"/> if at least one prior state can be undone.
    /// </summary>
    public bool CanUndo => _undoStack.Count > 0;

    /// <summary>
    /// Returns <see langword="true"/> if at least one undone state can be redone.
    /// </summary>
    public bool CanRedo => _redoStack.Count > 0;

    /// <summary>
    /// Number of states currently available in the undo history.
    /// </summary>
    public int UndoCount => _undoStack.Count;

    /// <summary>
    /// Number of states currently available in the redo history.
    /// </summary>
    public int RedoCount => _redoStack.Count;

    /// <summary>
    /// Records <paramref name="state"/> onto the undo history, evicting the oldest entry if
    /// <see cref="MaxCapacity"/> is exceeded, and clears the redo history.
    /// </summary>
    public void Push(T state)
    {
        PushBounded(_undoStack, state);
        _redoStack.Clear();
    }

    /// <summary>
    /// Pops the most recent state from the undo stack into <paramref name="previousState"/>
    /// and pushes <paramref name="currentState"/> onto the redo stack.
    /// </summary>
    public bool TryUndo(T currentState, out T previousState)
    {
        if (_undoStack.Count == 0)
        {
            previousState = default!;
            return false;
        }

        previousState = _undoStack.Last!.Value;
        _undoStack.RemoveLast();
        PushBounded(_redoStack, currentState);
        return true;
    }

    /// <summary>
    /// Pops the most recently undone state from the redo stack into <paramref name="nextState"/>
    /// and pushes <paramref name="currentState"/> back onto the undo stack.
    /// </summary>
    public bool TryRedo(T currentState, out T nextState)
    {
        if (_redoStack.Count == 0)
        {
            nextState = default!;
            return false;
        }

        nextState = _redoStack.Last!.Value;
        _redoStack.RemoveLast();
        PushBounded(_undoStack, currentState);
        return true;
    }

    /// <summary>
    /// Clears both the undo and redo history stacks.
    /// </summary>
    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
    }

    private void PushBounded(LinkedList<T> stack, T state)
    {
        stack.AddLast(state);
        while (stack.Count > MaxCapacity)
        {
            stack.RemoveFirst();
        }
    }
}

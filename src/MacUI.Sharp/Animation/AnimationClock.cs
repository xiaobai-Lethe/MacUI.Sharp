namespace MacUI.Sharp.Animation;

/// <summary>
/// Cooperative frame-driven animation scheduler that steps registered animations
/// and automatically prunes completed callbacks. Re-entrant safe during <see cref="Tick"/>.
/// </summary>
public sealed class AnimationClock
{
    private sealed class AnimationEntry : IDisposable
    {
        public Func<double, bool> Callback { get; }
        public bool IsActive { get; set; } = true;

        public AnimationEntry(Func<double, bool> callback)
        {
            Callback = callback;
        }

        public void Dispose()
        {
            IsActive = false;
        }
    }

    private readonly List<AnimationEntry> _entries = new();
    private readonly List<AnimationEntry> _pendingAdds = new();
    private bool _isTicking;
    private bool _clearRequested;

    /// <summary>
    /// Raised whenever a new active animation callback is registered on this clock,
    /// allowing hosts such as <c>MacWindowRoot</c> to wake from idle under demand-driven rendering.
    /// </summary>
    public event Action? AnimationRegistered;

    /// <summary>
    /// Total number of currently active animation callbacks (including callbacks queued during a tick).
    /// </summary>
    public int ActiveCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].IsActive)
                    count++;
            }

            for (int i = 0; i < _pendingAdds.Count; i++)
            {
                if (_pendingAdds[i].IsActive)
                    count++;
            }

            return count;
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> when at least one animation callback is registered and active.
    /// </summary>
    public bool HasActiveAnimations => ActiveCount > 0;

    /// <summary>
    /// Cumulative simulated time in seconds stepped through this clock.
    /// </summary>
    public double TotalElapsedSeconds { get; private set; }

    /// <summary>
    /// Registers a per-frame callback that receives delta time in seconds and returns
    /// <see langword="true"/> to stay active or <see langword="false"/> once finished.
    /// Disposing the returned handle cancels the callback early.
    /// </summary>
    public IDisposable Register(Func<double, bool> tickCallback)
    {
        if (tickCallback is null)
            throw new ArgumentNullException(nameof(tickCallback));

        var entry = new AnimationEntry(tickCallback);
        if (_isTicking)
        {
            _pendingAdds.Add(entry);
        }
        else
        {
            _entries.Add(entry);
        }

        AnimationRegistered?.Invoke();
        return entry;
    }

    /// <summary>
    /// Advances all active animation callbacks by <paramref name="deltaTimeSeconds"/> and prunes finished entries.
    /// Returns <see langword="true"/> if at least one active animation was stepped during this tick.
    /// </summary>
    public bool Tick(double deltaTimeSeconds)
    {
        if (double.IsNaN(deltaTimeSeconds) || double.IsInfinity(deltaTimeSeconds) || deltaTimeSeconds <= 0.0)
            return false;

        TotalElapsedSeconds += deltaTimeSeconds;

        if (_entries.Count == 0 && _pendingAdds.Count == 0)
            return false;

        bool anyTicked = false;
        _isTicking = true;
        _clearRequested = false;

        try
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_clearRequested)
                    break;

                AnimationEntry entry = _entries[i];
                if (!entry.IsActive)
                    continue;

                anyTicked = true;
                bool keepRunning;
                try
                {
                    keepRunning = entry.Callback(deltaTimeSeconds);
                }
                catch
                {
                    entry.IsActive = false;
                    throw;
                }

                if (!keepRunning)
                    entry.IsActive = false;
            }
        }
        finally
        {
            _isTicking = false;

            if (_clearRequested)
            {
                _entries.Clear();
                _pendingAdds.Clear();
                _clearRequested = false;
            }
            else
            {
                // Prune inactive entries in-place
                int writeIndex = 0;
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (_entries[i].IsActive)
                        _entries[writeIndex++] = _entries[i];
                }

                if (writeIndex < _entries.Count)
                    _entries.RemoveRange(writeIndex, _entries.Count - writeIndex);

                // Merge entries registered during this tick
                if (_pendingAdds.Count > 0)
                {
                    for (int i = 0; i < _pendingAdds.Count; i++)
                    {
                        if (_pendingAdds[i].IsActive)
                            _entries.Add(_pendingAdds[i]);
                    }

                    _pendingAdds.Clear();
                }
            }
        }

        return anyTicked;
    }

    /// <summary>
    /// Cancels and removes all active animation callbacks.
    /// </summary>
    public void Clear()
    {
        for (int i = 0; i < _entries.Count; i++)
            _entries[i].IsActive = false;

        for (int i = 0; i < _pendingAdds.Count; i++)
            _pendingAdds[i].IsActive = false;

        if (_isTicking)
        {
            _clearRequested = true;
        }
        else
        {
            _entries.Clear();
            _pendingAdds.Clear();
        }
    }
}

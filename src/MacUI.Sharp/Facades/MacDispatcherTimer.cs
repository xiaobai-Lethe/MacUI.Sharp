using System.Threading;

namespace MacUI.Sharp.Facades;

/// <summary>
/// UI-thread periodic timer backed by a single <see cref="Timer"/> that marshals <see cref="Tick"/>
/// callbacks onto <see cref="MacDispatcher.Post(Action)"/> (or executes inline when headless/unbound)
/// with a non-reentrant coalescing guard so slow handlers never pile up queued ticks.
/// Also supports deterministic headless stepping via <see cref="Step(TimeSpan)"/>.
/// </summary>
public sealed class MacDispatcherTimer : IDisposable
{
    private const long MaxTimerMilliseconds = 0xFFFFFFFEL; // System.Threading.Timer upper bound (uint.MaxValue - 1)
    private static readonly TimeSpan DefaultInterval = TimeSpan.FromMilliseconds(100);

    private readonly object _sync = new();
    private readonly TimerCallback _timerCallback;
    private readonly Action _dispatchTickCallback;
    private Timer? _timer;
    private TimeSpan _interval = DefaultInterval;
    private long _accumulatedTicks;
    private long _generation = 1;
    private long _queuedGeneration;
    private int _tickQueuedOrRunning;
    private int _tickExecuting;
    private volatile bool _isEnabled;
    private bool _disposed;
    private volatile object? _tag;

    /// <summary>
    /// Initializes a new stopped <see cref="MacDispatcherTimer"/> with the default 100ms <see cref="Interval"/>.
    /// </summary>
    public MacDispatcherTimer()
    {
        _timerCallback = OnTimerElapsed;
        _dispatchTickCallback = ExecuteDispatchedTick;
    }

    /// <summary>
    /// Initializes a new stopped <see cref="MacDispatcherTimer"/> with the specified <paramref name="interval"/>.
    /// </summary>
    public MacDispatcherTimer(TimeSpan interval)
        : this()
    {
        ValidateInterval(interval);
        _interval = interval;
    }

    /// <summary>
    /// Initializes a new stopped <see cref="MacDispatcherTimer"/> with the specified <paramref name="interval"/>
    /// and initial <see cref="Tick"/> subscriber.
    /// </summary>
    public MacDispatcherTimer(TimeSpan interval, EventHandler callback)
        : this(interval)
    {
        if (callback == null)
            throw new ArgumentNullException(nameof(callback));

        Tick += callback;
    }

    /// <summary>
    /// Raised on the UI thread (or inline when headless/unbound) each time <see cref="Interval"/> elapses.
    /// </summary>
    public event EventHandler? Tick;

    /// <summary>
    /// Gets or sets the interval between <see cref="Tick"/> notifications (default <c>100ms</c>).
    /// Must be strictly greater than <see cref="TimeSpan.Zero"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when set to a value less than or equal to <see cref="TimeSpan.Zero"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when set after the timer has been disposed.</exception>
    public TimeSpan Interval
    {
        get
        {
            lock (_sync)
                return _interval;
        }
        set
        {
            ValidateInterval(value);

            lock (_sync)
            {
                ThrowIfDisposedLocked();
                if (_interval == value)
                    return;

                _interval = value;
                if (_isEnabled && _timer != null)
                {
                    long periodMs = ToTimerMilliseconds(_interval);
                    ChangeTimerSafe(_timer, periodMs, periodMs);
                }
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the timer is currently running.
    /// </summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        private set => _isEnabled = value;
    }

    /// <summary>
    /// Gets or sets an arbitrary user-defined object associated with this timer.
    /// </summary>
    public object? Tag
    {
        get => _tag;
        set => _tag = value;
    }

    /// <summary>
    /// Starts the timer if it is not already running.
    /// </summary>
    /// <exception cref="ObjectDisposedException">Thrown if the timer has been disposed.</exception>
    public void Start()
    {
        lock (_sync)
        {
            ThrowIfDisposedLocked();
            if (_isEnabled)
                return;

            IsEnabled = true;
            _accumulatedTicks = 0;
            _generation++;

            long periodMs = ToTimerMilliseconds(_interval);
            _timer ??= new Timer(_timerCallback, null, Timeout.Infinite, Timeout.Infinite);
            ChangeTimerSafe(_timer, periodMs, periodMs);
        }
    }

    /// <summary>
    /// Stops the timer and resets any accumulated deterministic step time.
    /// </summary>
    public void Stop()
    {
        lock (_sync)
        {
            if (!_isEnabled)
                return;

            IsEnabled = false;
            _accumulatedTicks = 0;
            _generation++;

            if (_timer != null)
            {
                ChangeTimerSafe(_timer, Timeout.Infinite, Timeout.Infinite);
            }
        }
    }

    /// <summary>
    /// Deterministically advances the timer by <paramref name="elapsed"/> without wall-clock sleeps,
    /// firing <see cref="Tick"/> synchronously for each full <see cref="Interval"/> elapsed while
    /// <see cref="IsEnabled"/> is <see langword="true"/>.
    /// </summary>
    /// <param name="elapsed">Non-negative simulated elapsed time.</param>
    /// <returns>The number of <see cref="Tick"/> notifications fired during this step.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="elapsed"/> is negative.</exception>
    public int Step(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(elapsed), elapsed, "Elapsed duration cannot be negative.");

        if (elapsed == TimeSpan.Zero || !_isEnabled)
            return 0;

        // Non-reentrant guard: ignore re-entrant Step() calls originating inside a Tick handler.
        if (Interlocked.CompareExchange(ref _tickExecuting, 1, 0) != 0)
            return 0;

        long remainingTicks = elapsed.Ticks;
        int firedCount = 0;

        try
        {
            while (true)
            {
                EventHandler? handler;
                lock (_sync)
                {
                    if (!_isEnabled || _disposed)
                        break;

                    if (remainingTicks > 0)
                    {
                        long maxAdd = long.MaxValue - _accumulatedTicks;
                        long add = remainingTicks > maxAdd ? maxAdd : remainingTicks;
                        _accumulatedTicks += add;
                        remainingTicks -= add;
                    }

                    long intervalTicks = _interval.Ticks;
                    if (_accumulatedTicks < intervalTicks)
                    {
                        if (_timer != null)
                        {
                            long dueMs = ToTimerMilliseconds(TimeSpan.FromTicks(intervalTicks - _accumulatedTicks));
                            long periodMs = ToTimerMilliseconds(_interval);
                            ChangeTimerSafe(_timer, dueMs, periodMs);
                        }

                        break;
                    }

                    _accumulatedTicks -= intervalTicks;
                    handler = Tick;
                }

                firedCount++;
                handler?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            Volatile.Write(ref _tickExecuting, 0);
        }

        return firedCount;
    }

    /// <summary>
    /// Stops the timer and releases its underlying <see cref="Timer"/>.
    /// Safe to call multiple times.
    /// </summary>
    public void Dispose()
    {
        Timer? timerToDispose;
        lock (_sync)
        {
            if (_disposed)
                return;

            _disposed = true;
            IsEnabled = false;
            _accumulatedTicks = 0;
            _generation++;
            timerToDispose = _timer;
            _timer = null;
        }

        if (timerToDispose != null)
        {
            ChangeTimerSafe(timerToDispose, Timeout.Infinite, Timeout.Infinite);
            timerToDispose.Dispose();
        }
    }

    private void OnTimerElapsed(object? state)
    {
        lock (_sync)
        {
            if (!_isEnabled || _disposed)
                return;
        }

        // Coalesce overlapping timer firings while a prior tick is still queued or running.
        if (Interlocked.CompareExchange(ref _tickQueuedOrRunning, 1, 0) != 0)
            return;

        lock (_sync)
        {
            if (!_isEnabled || _disposed)
            {
                Volatile.Write(ref _tickQueuedOrRunning, 0);
                return;
            }

            _queuedGeneration = _generation;
        }

        try
        {
            MacDispatcher.Post(_dispatchTickCallback);
        }
        catch
        {
            Volatile.Write(ref _tickQueuedOrRunning, 0);
        }
    }

    private void ExecuteDispatchedTick()
    {
        bool acquiredExecuting = false;
        try
        {
            EventHandler? handler;
            lock (_sync)
            {
                if (!_isEnabled || _disposed || _queuedGeneration != _generation)
                    return;

                handler = Tick;
            }

            if (Interlocked.CompareExchange(ref _tickExecuting, 1, 0) != 0)
                return;

            acquiredExecuting = true;
            handler?.Invoke(this, EventArgs.Empty);
        }
        catch
        {
            // Never allow an unhandled Tick exception to terminate a ThreadPool timer thread.
        }
        finally
        {
            if (acquiredExecuting)
                Volatile.Write(ref _tickExecuting, 0);

            Volatile.Write(ref _tickQueuedOrRunning, 0);
        }
    }

    private void ThrowIfDisposedLocked()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(MacDispatcherTimer));
    }

    private static void ValidateInterval(TimeSpan interval)
    {
        if (interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(interval),
                interval,
                "Timer interval must be greater than TimeSpan.Zero.");
        }
    }

    private static long ToTimerMilliseconds(TimeSpan interval)
    {
        double totalMs = interval.TotalMilliseconds;
        if (totalMs >= MaxTimerMilliseconds)
            return MaxTimerMilliseconds;

        long ms = (long)Math.Ceiling(totalMs);
        return ms < 1L ? 1L : ms;
    }

    private static void ChangeTimerSafe(Timer timer, long dueTimeMs, long periodMs)
    {
        try
        {
            timer.Change(dueTimeMs, periodMs);
        }
        catch (ObjectDisposedException)
        {
            // Ignore benign races with concurrent Dispose().
        }
    }
}

using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;

namespace MacUI.Sharp.Facades;

/// <summary>
/// Avalonia <c>Dispatcher</c> and AntdUI async helper inspired UI thread dispatcher providing
/// cross-thread marshaling (<see cref="Post"/>, <see cref="InvokeAsync(Action)"/>, <see cref="InvokeAsync{T}"/>),
/// keyed debouncing (<see cref="Debounce"/>), and keyed rate-limiting (<see cref="Throttle"/>).
/// Executes inline when no <see cref="IPlatformHost"/> is bound (such as headless unit tests).
/// </summary>
public static class MacDispatcher
{
    private static readonly object Sync = new();
    private static readonly Dictionary<string, DebounceEntry> Debouncers = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, long> ThrottleTimestamps = new(StringComparer.Ordinal);

    private static IPlatformHost? _host;

    /// <summary>
    /// Gets the currently bound desktop platform host, or <see langword="null"/> in headless mode.
    /// </summary>
    public static IPlatformHost? CurrentHost
    {
        get
        {
            lock (Sync)
                return _host;
        }
    }

    /// <summary>
    /// Gets a value indicating whether a platform host is currently bound.
    /// </summary>
    public static bool IsBound => CurrentHost != null;

    /// <summary>
    /// Binds this dispatcher to a desktop <see cref="IPlatformHost"/> so posted callbacks run on the native UI thread.
    /// </summary>
    public static void Bind(IPlatformHost host)
    {
        if (host == null)
            throw new ArgumentNullException(nameof(host));

        lock (Sync)
            _host = host;
    }

    /// <summary>
    /// Unbinds the active <see cref="IPlatformHost"/>, returning the dispatcher to inline headless execution.
    /// </summary>
    public static void Unbind()
    {
        lock (Sync)
            _host = null;
    }

    /// <summary>
    /// Posts <paramref name="action"/> to the UI thread when bound, or invokes it inline when unbound.
    /// </summary>
    public static void Post(Action action)
    {
        if (action == null)
            throw new ArgumentNullException(nameof(action));

        IPlatformHost? host = CurrentHost;
        if (host != null)
            host.PostToUiThread(action);
        else
            action();
    }

    /// <summary>
    /// Marshals <paramref name="action"/> onto the UI thread and returns a <see cref="Task"/> that completes
    /// when execution finishes or faults with any exception thrown by <paramref name="action"/>.
    /// </summary>
    public static Task InvokeAsync(Action action)
    {
        if (action == null)
            throw new ArgumentNullException(nameof(action));

        var tcs = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try
            {
                action();
                tcs.TrySetResult(null);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });

        return tcs.Task;
    }

    /// <summary>
    /// Marshals <paramref name="func"/> onto the UI thread and returns a <see cref="Task{TResult}"/>
    /// yielding its return value.
    /// </summary>
    public static Task<T> InvokeAsync<T>(Func<T> func)
    {
        if (func == null)
            throw new ArgumentNullException(nameof(func));

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try
            {
                T result = func();
                tcs.TrySetResult(result);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });

        return tcs.Task;
    }

    /// <summary>
    /// Schedules <paramref name="action"/> to run on the UI thread after <paramref name="delayMs"/> milliseconds
    /// of inactivity for <paramref name="key"/>. Repeated calls with the same key reset the countdown and cancel
    /// previously scheduled callbacks.
    /// </summary>
    public static void Debounce(string key, int delayMs, Action action)
    {
        if (string.IsNullOrEmpty(key))
            throw new ArgumentException("Debounce key cannot be null or empty.", nameof(key));
        if (action == null)
            throw new ArgumentNullException(nameof(action));

        int effectiveDelay = Math.Max(0, delayMs);
        if (effectiveDelay == 0)
        {
            CancelDebounce(key);
            Post(action);
            return;
        }

        DebounceEntry? previous = null;
        var entry = new DebounceEntry(key, action);

        lock (Sync)
        {
            if (Debouncers.TryGetValue(key, out DebounceEntry? existing))
            {
                existing.Cancelled = true;
                previous = existing;
            }

            Debouncers[key] = entry;
            entry.Start(effectiveDelay, OnDebounceTimerElapsed);
        }

        previous?.DisposeTimer();
    }

    /// <summary>
    /// Executes <paramref name="action"/> via <see cref="Post"/> at most once per <paramref name="intervalMs"/>
    /// milliseconds for the given <paramref name="key"/>.
    /// Returns <see langword="true"/> if the action was dispatched, or <see langword="false"/> if throttled.
    /// </summary>
    public static bool Throttle(string key, int intervalMs, Action action)
    {
        if (string.IsNullOrEmpty(key))
            throw new ArgumentException("Throttle key cannot be null or empty.", nameof(key));
        if (action == null)
            throw new ArgumentNullException(nameof(action));

        long nowTicks = Stopwatch.GetTimestamp();
        int effectiveInterval = Math.Max(0, intervalMs);

        bool shouldRun;
        lock (Sync)
        {
            if (effectiveInterval == 0 || !ThrottleTimestamps.TryGetValue(key, out long lastTicks))
            {
                ThrottleTimestamps[key] = nowTicks;
                shouldRun = true;
            }
            else
            {
                double elapsedMs = (nowTicks - lastTicks) * 1000.0 / Stopwatch.Frequency;
                if (elapsedMs >= effectiveInterval)
                {
                    ThrottleTimestamps[key] = nowTicks;
                    shouldRun = true;
                }
                else
                {
                    shouldRun = false;
                }
            }
        }

        if (shouldRun)
            Post(action);

        return shouldRun;
    }

    /// <summary>
    /// Cancels and disposes a pending debounced callback associated with <paramref name="key"/>.
    /// Returns <see langword="true"/> if an active timer was found and cancelled.
    /// </summary>
    public static bool CancelDebounce(string key)
    {
        if (string.IsNullOrEmpty(key))
            return false;

        DebounceEntry? removed = null;
        lock (Sync)
        {
            if (Debouncers.TryGetValue(key, out DebounceEntry? entry))
            {
                entry.Cancelled = true;
                Debouncers.Remove(key);
                removed = entry;
            }
        }

        if (removed != null)
        {
            removed.DisposeTimer();
            return true;
        }

        return false;
    }

    /// <summary>
    /// Cancels all pending debounced timers and resets throttle history.
    /// </summary>
    public static void CancelAll()
    {
        DebounceEntry[] entries;
        lock (Sync)
        {
            entries = new DebounceEntry[Debouncers.Count];
            Debouncers.Values.CopyTo(entries, 0);
            foreach (DebounceEntry entry in entries)
                entry.Cancelled = true;

            Debouncers.Clear();
            ThrottleTimestamps.Clear();
        }

        for (int i = 0; i < entries.Length; i++)
            entries[i].DisposeTimer();
    }

    private static void OnDebounceTimerElapsed(object? state)
    {
        if (state is not DebounceEntry entry)
            return;

        bool shouldRun = false;
        lock (Sync)
        {
            if (!entry.Cancelled &&
                Debouncers.TryGetValue(entry.Key, out DebounceEntry? active) &&
                ReferenceEquals(active, entry))
            {
                Debouncers.Remove(entry.Key);
                entry.Cancelled = true;
                shouldRun = true;
            }
        }

        entry.DisposeTimer();

        if (shouldRun)
            Post(entry.Action);
    }

    private sealed class DebounceEntry
    {
        private Timer? _timer;

        public DebounceEntry(string key, Action action)
        {
            Key = key;
            Action = action;
        }

        public string Key { get; }
        public Action Action { get; }
        public bool Cancelled { get; set; }

        public void Start(int delayMs, TimerCallback callback)
        {
            _timer = new Timer(callback, this, Timeout.Infinite, Timeout.Infinite);
            _timer.Change(delayMs, Timeout.Infinite);
        }

        public void DisposeTimer()
        {
            Timer? timer = Interlocked.Exchange(ref _timer, null);
            timer?.Dispose();
        }
    }
}

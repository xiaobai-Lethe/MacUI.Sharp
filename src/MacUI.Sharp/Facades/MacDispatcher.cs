using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;

namespace MacUI.Sharp.Facades;

/// <summary>
/// Avalonia <c>Dispatcher</c> and AntdUI async helper inspired UI thread dispatcher providing
/// cross-thread marshaling (<see cref="Post"/>, <see cref="InvokeAsync(Action)"/>, <see cref="InvokeAsync{T}(Func{T})"/>),
/// background worker offloading (<see cref="RunBackgroundAsync(Action, Action?, Action{Exception}?, CancellationToken)"/>),
/// UI <see cref="SynchronizationContext"/> installation (<see cref="InstallSynchronizationContext"/>),
/// keyed debouncing (<see cref="Debounce"/>), and keyed rate-limiting (<see cref="Throttle"/>).
/// Executes inline when no <see cref="IPlatformHost"/> is bound (such as headless unit tests).
/// </summary>
public static class MacDispatcher
{
    private static readonly object Sync = new();
    private static readonly Dictionary<string, DebounceEntry> Debouncers = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, long> ThrottleTimestamps = new(StringComparer.Ordinal);

    private static IPlatformHost? _host;
    private static int? _uiThreadId;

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
    /// Gets the managed thread ID of the active UI message-loop thread, or <see langword="null"/> when unbound.
    /// </summary>
    public static int? UiThreadId
    {
        get
        {
            lock (Sync)
                return _uiThreadId;
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> if the caller is currently executing on the bound UI thread
    /// (or when running headless with no UI thread bound).
    /// </summary>
    public static bool CheckAccess()
    {
        int? uiThreadId = UiThreadId;
        return !uiThreadId.HasValue || Thread.CurrentThread.ManagedThreadId == uiThreadId.Value;
    }

    /// <summary>
    /// Throws an <see cref="InvalidOperationException"/> if called from a background thread while a UI
    /// thread is active, helping catch accidental cross-thread UI mutations early.
    /// </summary>
    public static void VerifyAccess()
    {
        if (!CheckAccess())
        {
            throw new InvalidOperationException(
                "Cross-thread UI access detected. Marshal UI updates onto the UI thread using MacDispatcher.Post(...) or await MacDispatcher.InvokeAsync(...).");
        }
    }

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
    /// Installs a <see cref="MacUiSynchronizationContext"/> on the current UI message-loop thread so that
    /// <c>async</c>/<c>await</c> continuations (e.g. after <c>await Task.Run(...)</c> or <c>await HttpClient.GetAsync(...)</c>)
    /// automatically resume safely back on the UI thread without freezing the interface.
    /// Dispose the returned scope when the message loop exits to restore the previous <see cref="SynchronizationContext"/>.
    /// </summary>
    public static IDisposable InstallSynchronizationContext(IPlatformHost host)
    {
        if (host == null)
            throw new ArgumentNullException(nameof(host));

        int currentThreadId = Thread.CurrentThread.ManagedThreadId;
        IPlatformHost? previousHost;
        int? previousThreadId;

        lock (Sync)
        {
            previousHost = _host;
            previousThreadId = _uiThreadId;
            _host = host;
            _uiThreadId = currentThreadId;
        }

        SynchronizationContext? previousContext = SynchronizationContext.Current;
        var uiContext = new MacUiSynchronizationContext(host, currentThreadId);
        SynchronizationContext.SetSynchronizationContext(uiContext);

        return new UiSyncContextScope(host, previousHost, previousThreadId, previousContext);
    }

    /// <summary>
    /// Unbinds the active <see cref="IPlatformHost"/>, returning the dispatcher to inline headless execution.
    /// </summary>
    public static void Unbind()
    {
        lock (Sync)
        {
            _host = null;
            _uiThreadId = null;
        }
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
    /// Marshals an asynchronous <paramref name="asyncAction"/> onto the UI thread and awaits its completion.
    /// </summary>
    public static Task InvokeTaskAsync(Func<Task> asyncAction)
    {
        if (asyncAction == null)
            throw new ArgumentNullException(nameof(asyncAction));

        var tcs = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(async () =>
        {
            try
            {
                await asyncAction().ConfigureAwait(false);
                tcs.TrySetResult(null);
            }
            catch (OperationCanceledException oce)
            {
                tcs.TrySetCanceled(oce.CancellationToken);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });

        return tcs.Task;
    }

    /// <summary>
    /// Marshals an asynchronous <paramref name="asyncFunc"/> onto the UI thread and returns its result.
    /// </summary>
    public static Task<T> InvokeTaskAsync<T>(Func<Task<T>> asyncFunc)
    {
        if (asyncFunc == null)
            throw new ArgumentNullException(nameof(asyncFunc));

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(async () =>
        {
            try
            {
                T result = await asyncFunc().ConfigureAwait(false);
                tcs.TrySetResult(result);
            }
            catch (OperationCanceledException oce)
            {
                tcs.TrySetCanceled(oce.CancellationToken);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });

        return tcs.Task;
    }

    /// <summary>
    /// Executes potentially slow or blocking synchronous <paramref name="work"/> on a background thread-pool
    /// thread so the UI never freezes, then automatically marshals <paramref name="onUiCompleted"/> or
    /// <paramref name="onUiError"/> safely back onto the UI thread.
    /// </summary>
    public static Task RunBackgroundAsync(
        Action work,
        Action? onUiCompleted = null,
        Action<Exception>? onUiError = null,
        CancellationToken cancellationToken = default)
    {
        if (work == null)
            throw new ArgumentNullException(nameof(work));

        return RunBackgroundCoreAsync(
            ct =>
            {
                ct.ThrowIfCancellationRequested();
                work();
                return Task.CompletedTask;
            },
            onUiCompleted,
            onUiError,
            cancellationToken);
    }

    /// <summary>
    /// Executes potentially slow or blocking synchronous <paramref name="work"/> on a background thread-pool
    /// thread so the UI never freezes, marshals <paramref name="onUiCompleted"/> or <paramref name="onUiError"/>
    /// safely back onto the UI thread, and returns the computed result.
    /// </summary>
    public static Task<T> RunBackgroundAsync<T>(
        Func<T> work,
        Action<T>? onUiCompleted = null,
        Action<Exception>? onUiError = null,
        CancellationToken cancellationToken = default)
    {
        if (work == null)
            throw new ArgumentNullException(nameof(work));

        return RunBackgroundCoreAsync(
            ct =>
            {
                ct.ThrowIfCancellationRequested();
                return Task.FromResult(work());
            },
            onUiCompleted,
            onUiError,
            cancellationToken);
    }

    /// <summary>
    /// Executes an asynchronous background operation <paramref name="asyncWork"/> off the UI thread so heavy
    /// I/O or computation never stalls rendering, then marshals <paramref name="onUiCompleted"/> or
    /// <paramref name="onUiError"/> safely back onto the UI thread.
    /// </summary>
    public static Task RunBackgroundAsync(
        Func<CancellationToken, Task> asyncWork,
        Action? onUiCompleted = null,
        Action<Exception>? onUiError = null,
        CancellationToken cancellationToken = default)
    {
        if (asyncWork == null)
            throw new ArgumentNullException(nameof(asyncWork));

        return RunBackgroundCoreAsync(asyncWork, onUiCompleted, onUiError, cancellationToken);
    }

    /// <summary>
    /// Executes an asynchronous background operation <paramref name="asyncWork"/> off the UI thread and
    /// marshals its result to <paramref name="onUiCompleted"/> (or error to <paramref name="onUiError"/>) on the UI thread.
    /// </summary>
    public static Task<T> RunBackgroundAsync<T>(
        Func<CancellationToken, Task<T>> asyncWork,
        Action<T>? onUiCompleted = null,
        Action<Exception>? onUiError = null,
        CancellationToken cancellationToken = default)
    {
        if (asyncWork == null)
            throw new ArgumentNullException(nameof(asyncWork));

        return RunBackgroundCoreAsync(asyncWork, onUiCompleted, onUiError, cancellationToken);
    }

    private static async Task RunBackgroundCoreAsync(
        Func<CancellationToken, Task> asyncWork,
        Action? onUiCompleted,
        Action<Exception>? onUiError,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Run(() => asyncWork(cancellationToken), cancellationToken).ConfigureAwait(false);
            if (onUiCompleted != null)
                await InvokeAsync(onUiCompleted).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (onUiError != null)
            {
                await InvokeAsync(() => onUiError(ex)).ConfigureAwait(false);
                return;
            }

            throw;
        }
    }

    private static async Task<T> RunBackgroundCoreAsync<T>(
        Func<CancellationToken, Task<T>> asyncWork,
        Action<T>? onUiCompleted,
        Action<Exception>? onUiError,
        CancellationToken cancellationToken)
    {
        try
        {
            T result = await Task.Run(() => asyncWork(cancellationToken), cancellationToken).ConfigureAwait(false);
            if (onUiCompleted != null)
                await InvokeAsync(() => onUiCompleted(result)).ConfigureAwait(false);
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (onUiError != null)
            {
                await InvokeAsync(() => onUiError(ex)).ConfigureAwait(false);
                return default!;
            }

            throw;
        }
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

    private sealed class UiSyncContextScope : IDisposable
    {
        private readonly IPlatformHost _installedHost;
        private readonly IPlatformHost? _previousHost;
        private readonly int? _previousThreadId;
        private readonly SynchronizationContext? _previousContext;
        private int _disposed;

        public UiSyncContextScope(
            IPlatformHost installedHost,
            IPlatformHost? previousHost,
            int? previousThreadId,
            SynchronizationContext? previousContext)
        {
            _installedHost = installedHost;
            _previousHost = previousHost;
            _previousThreadId = previousThreadId;
            _previousContext = previousContext;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            SynchronizationContext.SetSynchronizationContext(_previousContext);
            lock (Sync)
            {
                if (ReferenceEquals(_host, _installedHost))
                {
                    _host = _previousHost;
                    _uiThreadId = _previousThreadId;
                }
            }
        }
    }
}

/// <summary>
/// UI-thread <see cref="SynchronizationContext"/> installed automatically during <see cref="IPlatformHost.Run"/>
/// so <c>async</c>/<c>await</c> continuations resume safely on the MacUI.Sharp UI thread without blocking frames.
/// </summary>
public sealed class MacUiSynchronizationContext : SynchronizationContext
{
    private readonly IPlatformHost _host;
    private readonly int _uiThreadId;

    public MacUiSynchronizationContext(IPlatformHost host, int uiThreadId)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _uiThreadId = uiThreadId;
    }

    public override void Post(SendOrPostCallback d, object? state)
    {
        if (d == null)
            return;

        _host.PostToUiThread(() => d(state));
    }

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (d == null)
            return;

        if (Thread.CurrentThread.ManagedThreadId == _uiThreadId)
        {
            d(state);
            return;
        }

        Exception? captured = null;
        using var done = new ManualResetEventSlim(false);
        _host.PostToUiThread(() =>
        {
            try
            {
                d(state);
            }
            catch (Exception ex)
            {
                captured = ex;
            }
            finally
            {
                done.Set();
            }
        });

        done.Wait();
        if (captured != null)
            throw new InvalidOperationException("An exception occurred while executing a synchronous UI Send callback.", captured);
    }

    public override SynchronizationContext CreateCopy() =>
        new MacUiSynchronizationContext(_host, _uiThreadId);
}

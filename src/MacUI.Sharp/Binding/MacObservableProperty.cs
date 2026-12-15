using System.ComponentModel;

namespace MacUI.Sharp.Binding;

/// <summary>
/// Reactive observable property supporting <see cref="INotifyPropertyChanged"/>, typed change events,
/// disposable subscriptions, loop-safe two-way bindings, and computed derived projections.
/// </summary>
/// <typeparam name="T">Type of the stored value.</typeparam>
public sealed class MacObservableProperty<T> : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs ValuePropertyChangedArgs = new(nameof(Value));

    private readonly IEqualityComparer<T> _comparer;
    private readonly List<Subscription> _subscriptions = new();
    private readonly object _syncRoot = new();
    private IDisposable? _upstreamBinding;
    private T _value;

    /// <summary>
    /// Raised whenever <see cref="Value"/> changes, supplying <c>(oldValue, newValue)</c>.
    /// </summary>
    public event Action<T, T>? ValueChanged;

    /// <summary>
    /// Raised whenever <see cref="Value"/> changes for standard .NET data-binding integration.
    /// </summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Initializes a new observable property with the default value of <typeparamref name="T"/>.
    /// </summary>
    public MacObservableProperty()
        : this(default!, null)
    {
    }

    /// <summary>
    /// Initializes a new observable property with <paramref name="initialValue"/>.
    /// </summary>
    /// <param name="initialValue">The initial value stored by the property.</param>
    /// <param name="comparer">Optional equality comparer used to detect value changes. Defaults to <see cref="EqualityComparer{T}.Default"/>.</param>
    public MacObservableProperty(T initialValue, IEqualityComparer<T>? comparer = null)
    {
        _value = initialValue;
        _comparer = comparer ?? EqualityComparer<T>.Default;
    }

    /// <summary>
    /// Current value of this observable property. Assigning a different value (according to
    /// <see cref="EqualityComparer{T}.Default"/> or the configured comparer) notifies all listeners.
    /// </summary>
    public T Value
    {
        get => _value;
        set => SetValue(value);
    }

    /// <summary>
    /// Updates <see cref="Value"/> and notifies listeners if the value actually changed.
    /// </summary>
    /// <param name="value">The new value to assign.</param>
    /// <returns><see langword="true"/> if the value changed and notifications were raised; otherwise, <see langword="false"/>.</returns>
    public bool SetValue(T value)
    {
        if (_comparer.Equals(_value, value))
            return false;

        T oldValue = _value;
        _value = value;

        NotifyChanged(oldValue, value);
        return true;
    }

    /// <summary>
    /// Subscribes <paramref name="observer"/> to receive notifications when <see cref="Value"/> changes.
    /// </summary>
    /// <param name="observer">Callback invoked with the property value.</param>
    /// <param name="emitInitial">When <see langword="true"/>, immediately emits the current value.</param>
    /// <returns>An <see cref="IDisposable"/> handle that unsubscribes when disposed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="observer"/> is <see langword="null"/>.</exception>
    public IDisposable Subscribe(Action<T> observer, bool emitInitial = true)
    {
        if (observer == null)
            throw new ArgumentNullException(nameof(observer));

        var subscription = new Subscription(this, observer);
        lock (_syncRoot)
        {
            _subscriptions.Add(subscription);
        }

        if (emitInitial && !subscription.IsDisposed)
        {
            observer(_value);
        }

        return subscription;
    }

    /// <summary>
    /// Establishes a loop-safe bidirectional synchronization between this property and <paramref name="other"/>.
    /// Immediately synchronizes <paramref name="other"/> to match this property's current value.
    /// </summary>
    /// <param name="other">The peer observable property to synchronize bidirectionally with this property.</param>
    /// <returns>An <see cref="IDisposable"/> handle that severs the two-way binding when disposed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="other"/> is <see langword="null"/>.</exception>
    public IDisposable BindTwoWay(MacObservableProperty<T> other)
    {
        if (other == null)
            throw new ArgumentNullException(nameof(other));

        if (ReferenceEquals(this, other))
            return NoOpDisposable.Instance;

        return new TwoWayBinding(this, other);
    }

    /// <summary>
    /// Creates a derived computed <see cref="MacObservableProperty{TResult}"/> that automatically updates
    /// whenever this source property changes.
    /// </summary>
    /// <typeparam name="TResult">Type of the projected derived value.</typeparam>
    /// <param name="selector">Projection function mapping this property's value to the derived value.</param>
    /// <returns>A new observable property bound upstream to this property. Call <see cref="Detach"/> to sever the upstream subscription.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="selector"/> is <see langword="null"/>.</exception>
    public MacObservableProperty<TResult> Select<TResult>(Func<T, TResult> selector)
    {
        if (selector == null)
            throw new ArgumentNullException(nameof(selector));

        var derived = new MacObservableProperty<TResult>(selector(_value));
        IDisposable upstream = Subscribe(v => derived.Value = selector(v), emitInitial: false);
        derived.SetUpstreamBinding(upstream);
        return derived;
    }

    /// <summary>
    /// Creates a derived computed property combining this property with <paramref name="other"/>.
    /// </summary>
    /// <typeparam name="TOther">Type of the value held by <paramref name="other"/>.</typeparam>
    /// <typeparam name="TResult">Type of the combined derived value.</typeparam>
    /// <param name="other">The second source observable property to combine with this property.</param>
    /// <param name="combiner">Function combining the values of both source properties into a derived result.</param>
    /// <returns>A new observable property bound upstream to both sources. Call <see cref="Detach"/> to sever the upstream subscriptions.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="other"/> or <paramref name="combiner"/> is <see langword="null"/>.</exception>
    public MacObservableProperty<TResult> Combine<TOther, TResult>(
        MacObservableProperty<TOther> other,
        Func<T, TOther, TResult> combiner)
    {
        if (other == null)
            throw new ArgumentNullException(nameof(other));
        if (combiner == null)
            throw new ArgumentNullException(nameof(combiner));

        var derived = new MacObservableProperty<TResult>(combiner(_value, other._value));
        IDisposable subA = Subscribe(v => derived.Value = combiner(v, other._value), emitInitial: false);
        IDisposable subB = other.Subscribe(v => derived.Value = combiner(_value, v), emitInitial: false);
        derived.SetUpstreamBinding(new CompositeDisposable(subA, subB));
        return derived;
    }

    /// <summary>
    /// Disconnects this property from any upstream source if it was created via <see cref="Select{TResult}"/>
    /// or <see cref="Combine{TOther, TResult}"/>.
    /// </summary>
    public void Detach()
    {
        IDisposable? upstream = Interlocked.Exchange(ref _upstreamBinding, null);
        upstream?.Dispose();
    }

    /// <summary>
    /// Returns the string representation of <see cref="Value"/>, or an empty string when <see cref="Value"/> is <see langword="null"/>.
    /// </summary>
    /// <returns>The string representation of the current value.</returns>
    public override string ToString() => _value?.ToString() ?? string.Empty;

    internal void SetUpstreamBinding(IDisposable upstream)
    {
        IDisposable? previous = Interlocked.Exchange(ref _upstreamBinding, upstream);
        previous?.Dispose();
    }

    private void NotifyChanged(T oldValue, T newValue)
    {
        ValueChanged?.Invoke(oldValue, newValue);

        Subscription[]? snapshot = null;
        lock (_syncRoot)
        {
            if (_subscriptions.Count > 0)
            {
                snapshot = _subscriptions.ToArray();
            }
        }

        if (snapshot != null)
        {
            for (int i = 0; i < snapshot.Length; i++)
            {
                Subscription sub = snapshot[i];
                if (!sub.IsDisposed)
                {
                    sub.Observer(newValue);
                }
            }
        }

        PropertyChanged?.Invoke(this, ValuePropertyChangedArgs);
    }

    private void Unsubscribe(Subscription subscription)
    {
        lock (_syncRoot)
        {
            _subscriptions.Remove(subscription);
        }
    }

    private sealed class Subscription : IDisposable
    {
        private MacObservableProperty<T>? _owner;

        public Subscription(MacObservableProperty<T> owner, Action<T> observer)
        {
            _owner = owner;
            Observer = observer;
        }

        public Action<T> Observer { get; }

        public bool IsDisposed => _owner == null;

        public void Dispose()
        {
            MacObservableProperty<T>? owner = Interlocked.Exchange(ref _owner, null);
            owner?.Unsubscribe(this);
        }
    }

    private sealed class TwoWayBinding : IDisposable
    {
        private IDisposable? _forward;
        private IDisposable? _backward;
        private bool _isSyncing;

        public TwoWayBinding(MacObservableProperty<T> source, MacObservableProperty<T> target)
        {
            _isSyncing = true;
            try
            {
                target.Value = source.Value;
            }
            finally
            {
                _isSyncing = false;
            }

            _forward = source.Subscribe(value =>
            {
                if (_isSyncing)
                    return;

                _isSyncing = true;
                try
                {
                    target.Value = value;
                }
                finally
                {
                    _isSyncing = false;
                }
            }, emitInitial: false);

            _backward = target.Subscribe(value =>
            {
                if (_isSyncing)
                    return;

                _isSyncing = true;
                try
                {
                    source.Value = value;
                }
                finally
                {
                    _isSyncing = false;
                }
            }, emitInitial: false);
        }

        public void Dispose()
        {
            IDisposable? forward = Interlocked.Exchange(ref _forward, null);
            IDisposable? backward = Interlocked.Exchange(ref _backward, null);
            forward?.Dispose();
            backward?.Dispose();
        }
    }

    private sealed class CompositeDisposable : IDisposable
    {
        private IDisposable? _first;
        private IDisposable? _second;

        public CompositeDisposable(IDisposable first, IDisposable second)
        {
            _first = first;
            _second = second;
        }

        public void Dispose()
        {
            IDisposable? first = Interlocked.Exchange(ref _first, null);
            IDisposable? second = Interlocked.Exchange(ref _second, null);
            first?.Dispose();
            second?.Dispose();
        }
    }

    private sealed class NoOpDisposable : IDisposable
    {
        public static readonly NoOpDisposable Instance = new();

        public void Dispose()
        {
        }
    }
}

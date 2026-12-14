using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using MacUI.Sharp.Core;

namespace MacUI.Sharp.Binding;

/// <summary>
/// Deterministic, thread-safe scope that tracks <see cref="IDisposable"/> binding subscriptions
/// and automatically disposes all of them either manually via <see cref="Dispose"/> or automatically
/// when an attached <see cref="MacElement"/> detaches from the visual tree (configurable via
/// <see cref="DisposeOnDetach"/> to support temporary reparenting).
/// </summary>
public sealed class MacBindingScope : IDisposable
{
    private static readonly ConditionalWeakTable<MacElement, MacBindingScope> ElementScopes = new();
    private static readonly object TableSync = new();

    private readonly object _sync = new();
    private readonly List<IDisposable> _disposables = new();
    private int _disposedState;
    private bool _isDisposed;
    private MacElement? _attachedElement;
    private bool _removeFromTableOnDispose;
    private bool _disposeOnDetach = true;
    private bool _isSubscribedToDetach;

    /// <summary>
    /// Number of active <see cref="IDisposable"/> subscriptions currently held by this scope.
    /// </summary>
    public int Count
    {
        get
        {
            lock (_sync)
                return _disposables.Count;
        }
    }

    /// <summary>
    /// Indicates whether this scope has been disposed. Any subscription added after disposal is
    /// immediately disposed to prevent leaks.
    /// </summary>
    public bool IsDisposed => Volatile.Read(ref _disposedState) != 0;

    /// <summary>
    /// Indicates whether detaching the attached <see cref="MacElement"/> from the visual tree
    /// automatically disposes this scope. Set to <see langword="false"/> via
    /// <see cref="AttachTo(MacElement, bool)"/> or <see cref="Attach(MacElement, bool)"/>
    /// when an element will be temporarily reparented across containers.
    /// </summary>
    public bool DisposeOnDetach
    {
        get
        {
            lock (_sync)
                return _disposeOnDetach;
        }
    }

    /// <summary>
    /// Registers <paramref name="disposable"/> to be disposed when this scope is cleared or disposed.
    /// If this scope is already disposed, <paramref name="disposable"/> is disposed immediately.
    /// </summary>
    public MacBindingScope Add(IDisposable disposable)
    {
        if (disposable == null)
            throw new ArgumentNullException(nameof(disposable));

        bool disposeImmediately;
        lock (_sync)
        {
            if (_isDisposed || Volatile.Read(ref _disposedState) != 0)
            {
                disposeImmediately = true;
            }
            else
            {
                _disposables.Add(disposable);
                disposeImmediately = false;
            }
        }

        if (disposeImmediately)
            disposable.Dispose();

        return this;
    }

    /// <summary>
    /// Registers multiple <see cref="IDisposable"/> subscriptions with this scope.
    /// </summary>
    public MacBindingScope AddRange(params IDisposable[] disposables)
    {
        if (disposables == null)
            throw new ArgumentNullException(nameof(disposables));

        for (int i = 0; i < disposables.Length; i++)
        {
            if (disposables[i] != null)
                Add(disposables[i]);
        }

        return this;
    }

    /// <summary>
    /// Registers a sequence of <see cref="IDisposable"/> subscriptions with this scope.
    /// </summary>
    public MacBindingScope AddRange(IEnumerable<IDisposable> disposables)
    {
        if (disposables == null)
            throw new ArgumentNullException(nameof(disposables));

        foreach (IDisposable disposable in disposables)
        {
            if (disposable != null)
                Add(disposable);
        }

        return this;
    }

    /// <summary>
    /// Disposes and removes all currently tracked subscriptions while keeping this scope active for reuse.
    /// </summary>
    public void Clear()
    {
        IDisposable[]? snapshot;
        lock (_sync)
        {
            if (_disposables.Count == 0)
                return;

            snapshot = _disposables.ToArray();
            _disposables.Clear();
        }

        DisposeAll(snapshot);
    }

    /// <summary>
    /// Binds this scope's lifetime to <paramref name="element"/>. When <paramref name="disposeOnDetach"/>
    /// is <see langword="true"/> (default), raising <see cref="MacElement.DetachedFromVisualTree"/>
    /// automatically disposes this scope; pass <see langword="false"/> to keep bindings alive across
    /// temporary reparenting and dispose manually.
    /// </summary>
    public MacBindingScope Attach(MacElement element, bool disposeOnDetach = true)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        AttachInternal(element, removeFromTableOnDispose: false, disposeOnDetach: disposeOnDetach);
        return this;
    }

    /// <summary>
    /// Gets or creates a lifecycle-bound <see cref="MacBindingScope"/> attached to <paramref name="element"/>.
    /// When <paramref name="disposeOnDetach"/> is <see langword="true"/> (default), raising
    /// <see cref="MacElement.DetachedFromVisualTree"/> automatically disposes and unhooks every
    /// subscription registered in the scope; pass <see langword="false"/> to preserve bindings
    /// across temporary reparenting until <see cref="Dispose"/> is called explicitly.
    /// </summary>
    public static MacBindingScope AttachTo(MacElement element, bool disposeOnDetach = true)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        while (true)
        {
            MacBindingScope scope;
            bool isExisting;
            lock (TableSync)
            {
                if (ElementScopes.TryGetValue(element, out MacBindingScope? existing) && !existing.IsDisposed)
                {
                    scope = existing;
                    isExisting = true;
                }
                else
                {
                    if (existing != null)
                        ElementScopes.Remove(element);

                    scope = new MacBindingScope();
                    ElementScopes.Add(element, scope);
                    isExisting = false;
                }
            }

            // Wire element events outside TableSync to prevent lock-order inversion with Dispose().
            scope.AttachInternal(element, removeFromTableOnDispose: true, disposeOnDetach: disposeOnDetach);
            if (!isExisting || !scope.IsDisposed)
                return scope;
        }
    }

    internal static MacBindingScope GetOrAttach(MacElement element)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        lock (TableSync)
        {
            if (ElementScopes.TryGetValue(element, out MacBindingScope? existing) && !existing.IsDisposed)
                return existing;
        }

        return AttachTo(element, disposeOnDetach: true);
    }

    /// <summary>
    /// Disposes every tracked subscription, detaches from any attached <see cref="MacElement"/>,
    /// and marks this scope as disposed. Strictly idempotent and thread-safe.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedState, 1) != 0)
            return;

        IDisposable[]? snapshot;
        MacElement? attachedElement;
        bool removeFromTable;
        bool wasSubscribed;

        lock (_sync)
        {
            _isDisposed = true;
            snapshot = _disposables.Count > 0 ? _disposables.ToArray() : null;
            _disposables.Clear();
            attachedElement = _attachedElement;
            removeFromTable = _removeFromTableOnDispose;
            wasSubscribed = _isSubscribedToDetach;
            _attachedElement = null;
            _removeFromTableOnDispose = false;
            _isSubscribedToDetach = false;
        }

        if (attachedElement != null)
        {
            if (wasSubscribed)
                attachedElement.DetachedFromVisualTree -= OnAttachedElementDetached;

            if (removeFromTable)
            {
                lock (TableSync)
                {
                    if (ElementScopes.TryGetValue(attachedElement, out MacBindingScope? mapped) &&
                        ReferenceEquals(mapped, this))
                    {
                        ElementScopes.Remove(attachedElement);
                    }
                }
            }
        }

        if (snapshot != null)
            DisposeAll(snapshot);
    }

    private void AttachInternal(MacElement element, bool removeFromTableOnDispose, bool disposeOnDetach)
    {
        MacElement? previousElement = null;
        bool previousRemoveFromTable = false;
        bool previousSubscribed = false;
        bool needSubscribe = false;
        bool needUnsubscribeSame = false;

        lock (_sync)
        {
            if (_isDisposed || Volatile.Read(ref _disposedState) != 0)
                return;

            if (ReferenceEquals(_attachedElement, element))
            {
                _removeFromTableOnDispose |= removeFromTableOnDispose;
                if (_disposeOnDetach != disposeOnDetach)
                {
                    _disposeOnDetach = disposeOnDetach;
                    if (disposeOnDetach && !_isSubscribedToDetach)
                    {
                        _isSubscribedToDetach = true;
                        needSubscribe = true;
                    }
                    else if (!disposeOnDetach && _isSubscribedToDetach)
                    {
                        _isSubscribedToDetach = false;
                        needUnsubscribeSame = true;
                    }
                }
            }
            else
            {
                previousElement = _attachedElement;
                previousRemoveFromTable = _removeFromTableOnDispose;
                previousSubscribed = _isSubscribedToDetach;

                _attachedElement = element;
                _removeFromTableOnDispose = removeFromTableOnDispose;
                _disposeOnDetach = disposeOnDetach;
                _isSubscribedToDetach = disposeOnDetach;
                needSubscribe = disposeOnDetach;
            }
        }

        if (previousElement != null)
        {
            if (previousSubscribed)
                previousElement.DetachedFromVisualTree -= OnAttachedElementDetached;

            if (previousRemoveFromTable)
            {
                lock (TableSync)
                {
                    if (ElementScopes.TryGetValue(previousElement, out MacBindingScope? mapped) &&
                        ReferenceEquals(mapped, this))
                    {
                        ElementScopes.Remove(previousElement);
                    }
                }
            }
        }

        if (needUnsubscribeSame)
        {
            element.DetachedFromVisualTree -= OnAttachedElementDetached;
        }

        if (needSubscribe)
        {
            element.DetachedFromVisualTree += OnAttachedElementDetached;

            bool mustRollback;
            lock (_sync)
            {
                mustRollback =
                    _isDisposed ||
                    Volatile.Read(ref _disposedState) != 0 ||
                    !_disposeOnDetach ||
                    !ReferenceEquals(_attachedElement, element);
            }

            if (mustRollback)
                element.DetachedFromVisualTree -= OnAttachedElementDetached;
        }
    }

    private void OnAttachedElementDetached()
    {
        bool shouldDispose;
        lock (_sync)
            shouldDispose = !_isDisposed && Volatile.Read(ref _disposedState) == 0 && _disposeOnDetach;

        if (shouldDispose)
            Dispose();
    }

    private static void DisposeAll(IDisposable[] items)
    {
        Exception? firstException = null;
        List<Exception>? additionalExceptions = null;

        for (int i = items.Length - 1; i >= 0; i--)
        {
            try
            {
                items[i].Dispose();
            }
            catch (Exception ex)
            {
                if (firstException == null)
                {
                    firstException = ex;
                }
                else
                {
                    additionalExceptions ??= new List<Exception> { firstException };
                    additionalExceptions.Add(ex);
                }
            }
        }

        if (additionalExceptions != null)
            throw new AggregateException(additionalExceptions);

        if (firstException != null)
            ExceptionDispatchInfo.Capture(firstException).Throw();
    }
}

/// <summary>
/// Fluent lifetime management extensions for registering <see cref="IDisposable"/> bindings
/// with a <see cref="MacBindingScope"/> or directly with a <see cref="MacElement"/>'s visual-tree lifecycle.
/// </summary>
public static class MacBindingScopeExtensions
{
    /// <summary>
    /// Adds <paramref name="disposable"/> to <paramref name="scope"/> and returns it for fluent chaining.
    /// </summary>
    public static T DisposeWith<T>(this T disposable, MacBindingScope scope) where T : IDisposable
    {
        if (disposable is null)
            throw new ArgumentNullException(nameof(disposable));
        if (scope == null)
            throw new ArgumentNullException(nameof(scope));

        scope.Add(disposable);
        return disposable;
    }

    /// <summary>
    /// Attaches <paramref name="disposable"/> to the lifecycle-bound <see cref="MacBindingScope"/>
    /// associated with <paramref name="element"/>. Preserves any existing scope's
    /// <see cref="MacBindingScope.DisposeOnDetach"/> setting (defaulting to <see langword="true"/>
    /// when creating a new scope).
    /// </summary>
    public static T DisposeWith<T>(this T disposable, MacElement element) where T : IDisposable
    {
        if (disposable is null)
            throw new ArgumentNullException(nameof(disposable));
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        MacBindingScope.GetOrAttach(element).Add(disposable);
        return disposable;
    }

    /// <summary>
    /// Attaches <paramref name="disposable"/> to the lifecycle-bound <see cref="MacBindingScope"/>
    /// associated with <paramref name="element"/> and explicitly configures whether detaching from
    /// the visual tree disposes the scope.
    /// </summary>
    public static T DisposeWith<T>(this T disposable, MacElement element, bool disposeOnDetach) where T : IDisposable
    {
        if (disposable is null)
            throw new ArgumentNullException(nameof(disposable));
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        MacBindingScope.AttachTo(element, disposeOnDetach).Add(disposable);
        return disposable;
    }
}

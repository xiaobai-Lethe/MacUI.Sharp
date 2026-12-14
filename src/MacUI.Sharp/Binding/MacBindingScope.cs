using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using MacUI.Sharp.Core;

namespace MacUI.Sharp.Binding;

/// <summary>
/// Deterministic, thread-safe scope that tracks <see cref="IDisposable"/> binding subscriptions
/// and automatically disposes all of them either manually via <see cref="Dispose"/> or automatically
/// when an attached <see cref="MacElement"/> detaches from the visual tree.
/// </summary>
public sealed class MacBindingScope : IDisposable
{
    private static readonly ConditionalWeakTable<MacElement, MacBindingScope> ElementScopes = new();
    private static readonly object TableSync = new();

    private readonly object _sync = new();
    private readonly List<IDisposable> _disposables = new();
    private bool _isDisposed;
    private MacElement? _attachedElement;
    private bool _removeFromTableOnDispose;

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
    public bool IsDisposed
    {
        get
        {
            lock (_sync)
                return _isDisposed;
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
            if (_isDisposed)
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
    /// Binds this scope's lifetime to <paramref name="element"/> so that when
    /// <see cref="MacElement.DetachedFromVisualTree"/> fires, this scope is automatically disposed.
    /// </summary>
    public MacBindingScope Attach(MacElement element)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        AttachInternal(element, removeFromTableOnDispose: false);
        return this;
    }

    /// <summary>
    /// Gets or creates a lifecycle-bound <see cref="MacBindingScope"/> attached to <paramref name="element"/>.
    /// When <paramref name="element"/> raises <see cref="MacElement.DetachedFromVisualTree"/>, every
    /// subscription registered in the scope is automatically disposed and unhooked.
    /// </summary>
    public static MacBindingScope AttachTo(MacElement element)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        lock (TableSync)
        {
            if (ElementScopes.TryGetValue(element, out MacBindingScope? existing) && !existing.IsDisposed)
                return existing;

            if (existing != null)
                ElementScopes.Remove(element);

            var scope = new MacBindingScope();
            scope.AttachInternal(element, removeFromTableOnDispose: true);
            ElementScopes.Add(element, scope);
            return scope;
        }
    }

    /// <summary>
    /// Disposes every tracked subscription, detaches from any attached <see cref="MacElement"/>,
    /// and marks this scope as disposed. Safe to invoke multiple times.
    /// </summary>
    public void Dispose()
    {
        IDisposable[]? snapshot;
        MacElement? attachedElement;
        bool removeFromTable;

        lock (_sync)
        {
            if (_isDisposed)
                return;

            _isDisposed = true;
            snapshot = _disposables.Count > 0 ? _disposables.ToArray() : null;
            _disposables.Clear();
            attachedElement = _attachedElement;
            removeFromTable = _removeFromTableOnDispose;
            _attachedElement = null;
            _removeFromTableOnDispose = false;
        }

        if (attachedElement != null)
        {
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

    private void AttachInternal(MacElement element, bool removeFromTableOnDispose)
    {
        MacElement? previousElement = null;
        bool previousRemoveFromTable = false;

        lock (_sync)
        {
            if (_isDisposed)
                return;

            if (ReferenceEquals(_attachedElement, element))
            {
                _removeFromTableOnDispose |= removeFromTableOnDispose;
                return;
            }

            previousElement = _attachedElement;
            previousRemoveFromTable = _removeFromTableOnDispose;
            _attachedElement = element;
            _removeFromTableOnDispose = removeFromTableOnDispose;
        }

        if (previousElement != null)
        {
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

        element.DetachedFromVisualTree += OnAttachedElementDetached;
    }

    private void OnAttachedElementDetached()
    {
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
    /// associated with <paramref name="element"/> so it is automatically disposed when
    /// <paramref name="element"/> detaches from the visual tree.
    /// </summary>
    public static T DisposeWith<T>(this T disposable, MacElement element) where T : IDisposable
    {
        if (disposable is null)
            throw new ArgumentNullException(nameof(disposable));
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        MacBindingScope.AttachTo(element).Add(disposable);
        return disposable;
    }
}

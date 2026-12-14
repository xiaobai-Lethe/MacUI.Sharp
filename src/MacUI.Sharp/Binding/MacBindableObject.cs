using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;

namespace MacUI.Sharp.Binding;

/// <summary>
/// Zero-boilerplate MVVM ViewModel base class implementing <see cref="INotifyPropertyChanged"/>
/// with <see cref="SetProperty{T}(ref T, T, string?)"/>, <see cref="OnPropertyChanged(string?)"/>,
/// and deterministic <see cref="Subscribe(string, Action)"/> subscriptions across .NET 4.8 through .NET 11.
/// </summary>
public abstract class MacBindableObject : INotifyPropertyChanged
{
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Updates <paramref name="field"/> when <paramref name="value"/> differs according to
    /// <see cref="EqualityComparer{T}.Default"/> and raises <see cref="PropertyChanged"/>.
    /// </summary>
    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>
    /// Updates <paramref name="field"/>, raises <see cref="PropertyChanged"/>, and invokes
    /// <paramref name="onChanged"/> when the value actually changed.
    /// </summary>
    protected bool SetProperty<T>(ref T field, T value, Action onChanged, [CallerMemberName] string? propertyName = null)
    {
        if (!SetProperty(ref field, value, propertyName))
            return false;

        onChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Raises <see cref="PropertyChanged"/> for <paramref name="propertyName"/>.
    /// </summary>
    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName ?? string.Empty));
    }

    /// <summary>
    /// Subscribes <paramref name="handler"/> to fire whenever <paramref name="propertyName"/> changes
    /// (or whenever any property changes when <paramref name="propertyName"/> is empty).
    /// Disposing the returned handle unsubscribes deterministically.
    /// </summary>
    public IDisposable Subscribe(string propertyName, Action handler)
    {
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));

        return MacBindableExtensions.SubscribeProperty(this, propertyName, handler);
    }
}

/// <summary>
/// Fluent one-line MVVM binding extensions connecting <see cref="INotifyPropertyChanged"/> and
/// <see cref="MacBindableObject"/> ViewModels directly to MacUI.Sharp controls.
/// </summary>
public static class MacBindableExtensions
{
    /// <summary>
    /// Subscribes <paramref name="handler"/> to <see cref="INotifyPropertyChanged.PropertyChanged"/>
    /// for <paramref name="propertyName"/> and returns a deterministic <see cref="IDisposable"/> handle.
    /// </summary>
    public static IDisposable SubscribeProperty(
        this INotifyPropertyChanged source,
        string propertyName,
        Action handler)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));

        string target = propertyName ?? string.Empty;
        PropertyChangedEventHandler listener = (_, e) =>
        {
            if (target.Length == 0 ||
                string.IsNullOrEmpty(e.PropertyName) ||
                string.Equals(e.PropertyName, target, StringComparison.Ordinal))
            {
                handler();
            }
        };

        source.PropertyChanged += listener;
        return new PropertySubscription(source, listener);
    }

    /// <summary>
    /// Binds a <see cref="MacLabel.Text"/> property one-way to <paramref name="source"/>.
    /// Immediately synchronizes the current value and updates automatically on property change.
    /// </summary>
    public static IDisposable BindText<TSource>(
        this MacLabel label,
        TSource source,
        string propertyName,
        Func<TSource, string?> getter)
        where TSource : INotifyPropertyChanged
    {
        if (label == null) throw new ArgumentNullException(nameof(label));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        void Sync() => label.Text = getter(source) ?? string.Empty;
        Sync();
        return source.SubscribeProperty(propertyName, Sync);
    }

    /// <summary>
    /// Binds a <see cref="MacLabel.Text"/> property one-way to <paramref name="source"/> using a parameterless getter.
    /// </summary>
    public static IDisposable BindText(
        this MacLabel label,
        INotifyPropertyChanged source,
        string propertyName,
        Func<string?> getter)
    {
        if (label == null) throw new ArgumentNullException(nameof(label));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        void Sync() => label.Text = getter() ?? string.Empty;
        Sync();
        return source.SubscribeProperty(propertyName, Sync);
    }

    /// <summary>
    /// Binds a <see cref="MacPushButton.Text"/> property one-way to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindText<TSource>(
        this MacPushButton button,
        TSource source,
        string propertyName,
        Func<TSource, string?> getter)
        where TSource : INotifyPropertyChanged
    {
        if (button == null) throw new ArgumentNullException(nameof(button));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        void Sync() => button.Text = getter(source) ?? string.Empty;
        Sync();
        return source.SubscribeProperty(propertyName, Sync);
    }

    /// <summary>
    /// Binds a <see cref="MacTextField.Text"/> property one-way (or loop-safe two-way when <paramref name="setter"/> is provided).
    /// </summary>
    public static IDisposable BindText<TSource>(
        this MacTextField textField,
        TSource source,
        string propertyName,
        Func<TSource, string?> getter,
        Action<TSource, string>? setter = null)
        where TSource : INotifyPropertyChanged
    {
        if (textField == null) throw new ArgumentNullException(nameof(textField));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        bool syncing = false;
        void SyncToControl()
        {
            if (syncing) return;
            syncing = true;
            try
            {
                textField.Text = getter(source) ?? string.Empty;
            }
            finally
            {
                syncing = false;
            }
        }

        SyncToControl();
        IDisposable sourceSub = source.SubscribeProperty(propertyName, SyncToControl);

        if (setter == null)
            return sourceSub;

        Action<string> onControlChanged = text =>
        {
            if (syncing) return;
            syncing = true;
            try
            {
                setter(source, text ?? string.Empty);
            }
            finally
            {
                syncing = false;
            }

            string currentSource = getter(source) ?? string.Empty;
            if (!string.Equals(textField.Text, currentSource, StringComparison.Ordinal))
            {
                SyncToControl();
            }
        };

        textField.TextChanged += onControlChanged;
        return new ActionDisposable(() =>
        {
            textField.TextChanged -= onControlChanged;
            sourceSub.Dispose();
        });
    }

    /// <summary>
    /// Binds a <see cref="MacTextArea.Text"/> property one-way (or loop-safe two-way when <paramref name="setter"/> is provided).
    /// </summary>
    public static IDisposable BindText<TSource>(
        this MacTextArea textArea,
        TSource source,
        string propertyName,
        Func<TSource, string?> getter,
        Action<TSource, string>? setter = null)
        where TSource : INotifyPropertyChanged
    {
        if (textArea == null) throw new ArgumentNullException(nameof(textArea));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        bool syncing = false;
        void SyncToControl()
        {
            if (syncing) return;
            syncing = true;
            try
            {
                textArea.Text = getter(source) ?? string.Empty;
            }
            finally
            {
                syncing = false;
            }
        }

        SyncToControl();
        IDisposable sourceSub = source.SubscribeProperty(propertyName, SyncToControl);

        if (setter == null)
            return sourceSub;

        Action<string> onControlChanged = text =>
        {
            if (syncing) return;
            syncing = true;
            try
            {
                setter(source, text ?? string.Empty);
            }
            finally
            {
                syncing = false;
            }

            string currentSource = getter(source) ?? string.Empty;
            if (!string.Equals(textArea.Text, currentSource, StringComparison.Ordinal))
            {
                SyncToControl();
            }
        };

        textArea.TextChanged += onControlChanged;
        return new ActionDisposable(() =>
        {
            textArea.TextChanged -= onControlChanged;
            sourceSub.Dispose();
        });
    }

    /// <summary>
    /// Binds a <see cref="MacCheckBox.IsChecked"/> property one-way or two-way to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindChecked<TSource>(
        this MacCheckBox checkBox,
        TSource source,
        string propertyName,
        Func<TSource, bool> getter,
        Action<TSource, bool>? setter = null)
        where TSource : INotifyPropertyChanged
    {
        if (checkBox == null) throw new ArgumentNullException(nameof(checkBox));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        bool syncing = false;
        void SyncToControl()
        {
            if (syncing) return;
            syncing = true;
            try
            {
                checkBox.IsChecked = getter(source);
            }
            finally
            {
                syncing = false;
            }
        }

        SyncToControl();
        IDisposable sourceSub = source.SubscribeProperty(propertyName, SyncToControl);

        if (setter == null)
            return sourceSub;

        Action<bool> onChanged = val =>
        {
            if (syncing) return;
            syncing = true;
            try
            {
                setter(source, val);
            }
            finally
            {
                syncing = false;
            }

            if (checkBox.IsChecked != getter(source))
            {
                SyncToControl();
            }
        };

        checkBox.CheckedChanged += onChanged;
        return new ActionDisposable(() =>
        {
            checkBox.CheckedChanged -= onChanged;
            sourceSub.Dispose();
        });
    }

    /// <summary>
    /// Binds a <see cref="MacSwitch.IsOn"/> property one-way or two-way to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindIsOn<TSource>(
        this MacSwitch toggleSwitch,
        TSource source,
        string propertyName,
        Func<TSource, bool> getter,
        Action<TSource, bool>? setter = null)
        where TSource : INotifyPropertyChanged
    {
        if (toggleSwitch == null) throw new ArgumentNullException(nameof(toggleSwitch));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        bool syncing = false;
        void SyncToControl()
        {
            if (syncing) return;
            syncing = true;
            try
            {
                toggleSwitch.IsOn = getter(source);
            }
            finally
            {
                syncing = false;
            }
        }

        SyncToControl();
        IDisposable sourceSub = source.SubscribeProperty(propertyName, SyncToControl);

        if (setter == null)
            return sourceSub;

        Action<bool> onToggled = val =>
        {
            if (syncing) return;
            syncing = true;
            try
            {
                setter(source, val);
            }
            finally
            {
                syncing = false;
            }

            if (toggleSwitch.IsOn != getter(source))
            {
                SyncToControl();
            }
        };

        toggleSwitch.Toggled += onToggled;
        return new ActionDisposable(() =>
        {
            toggleSwitch.Toggled -= onToggled;
            sourceSub.Dispose();
        });
    }

    /// <summary>
    /// Binds a <see cref="MacSlider.Value"/> property one-way or two-way to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindValue<TSource>(
        this MacSlider slider,
        TSource source,
        string propertyName,
        Func<TSource, double> getter,
        Action<TSource, double>? setter = null)
        where TSource : INotifyPropertyChanged
    {
        if (slider == null) throw new ArgumentNullException(nameof(slider));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        bool syncing = false;
        void SyncToControl()
        {
            if (syncing) return;
            syncing = true;
            try
            {
                slider.Value = getter(source);
            }
            finally
            {
                syncing = false;
            }
        }

        SyncToControl();
        IDisposable sourceSub = source.SubscribeProperty(propertyName, SyncToControl);

        if (setter == null)
            return sourceSub;

        Action<double> onChanged = val =>
        {
            if (syncing) return;
            syncing = true;
            try
            {
                setter(source, val);
            }
            finally
            {
                syncing = false;
            }

            if (!MathHelper.Approximately(slider.Value, getter(source)))
            {
                SyncToControl();
            }
        };

        slider.ValueChanged += onChanged;
        return new ActionDisposable(() =>
        {
            slider.ValueChanged -= onChanged;
            sourceSub.Dispose();
        });
    }

    /// <summary>
    /// Binds a <see cref="MacProgressBar.Value"/> property one-way to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindValue<TSource>(
        this MacProgressBar progressBar,
        TSource source,
        string propertyName,
        Func<TSource, double> getter)
        where TSource : INotifyPropertyChanged
    {
        if (progressBar == null) throw new ArgumentNullException(nameof(progressBar));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        void Sync() => progressBar.Value = getter(source);
        Sync();
        return source.SubscribeProperty(propertyName, Sync);
    }

    /// <summary>
    /// Binds <see cref="MacElement.IsEnabled"/> one-way to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindEnabled<TSource>(
        this MacElement element,
        TSource source,
        string propertyName,
        Func<TSource, bool> getter)
        where TSource : INotifyPropertyChanged
    {
        if (element == null) throw new ArgumentNullException(nameof(element));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        void Sync() => element.IsEnabled = getter(source);
        Sync();
        return source.SubscribeProperty(propertyName, Sync);
    }

    /// <summary>
    /// Binds <see cref="MacElement.IsVisible"/> one-way to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindVisible<TSource>(
        this MacElement element,
        TSource source,
        string propertyName,
        Func<TSource, bool> getter)
        where TSource : INotifyPropertyChanged
    {
        if (element == null) throw new ArgumentNullException(nameof(element));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        void Sync() => element.IsVisible = getter(source);
        Sync();
        return source.SubscribeProperty(propertyName, Sync);
    }

    private sealed class PropertySubscription : IDisposable
    {
        private INotifyPropertyChanged? _source;
        private readonly PropertyChangedEventHandler _handler;

        public PropertySubscription(INotifyPropertyChanged source, PropertyChangedEventHandler handler)
        {
            _source = source;
            _handler = handler;
        }

        public void Dispose()
        {
            INotifyPropertyChanged? source = Interlocked.Exchange(ref _source, null);
            if (source != null)
                source.PropertyChanged -= _handler;
        }
    }

    private sealed class ActionDisposable : IDisposable
    {
        private Action? _onDispose;

        public ActionDisposable(Action onDispose)
        {
            _onDispose = onDispose;
        }

        public void Dispose()
        {
            Action? action = Interlocked.Exchange(ref _onDispose, null);
            action?.Invoke();
        }
    }
}

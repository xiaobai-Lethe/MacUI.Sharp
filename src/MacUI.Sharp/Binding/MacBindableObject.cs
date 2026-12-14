using System.Collections;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;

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
/// Validation-aware MVVM ViewModel base class extending <see cref="MacBindableObject"/> with full
/// <see cref="INotifyDataErrorInfo"/> support (<see cref="SetError"/>, <see cref="ClearErrors"/>,
/// <see cref="HasErrors"/>, <see cref="GetErrors"/>, and <see cref="ErrorsChanged"/>).
/// </summary>
public abstract class MacBindableValidationObject : MacBindableObject, INotifyDataErrorInfo
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    /// <inheritdoc />
    public bool HasErrors => _errors.Count > 0;

    /// <inheritdoc />
    public IEnumerable GetErrors(string? propertyName)
    {
        if (string.IsNullOrEmpty(propertyName))
        {
            if (_errors.Count == 0)
                return Array.Empty<string>();

            var all = new List<string>();
            foreach (KeyValuePair<string, List<string>> entry in _errors)
            {
                all.AddRange(entry.Value);
            }

            return all;
        }

        if (_errors.TryGetValue(propertyName!, out List<string>? list) && list.Count > 0)
            return list.ToArray();

        return Array.Empty<string>();
    }

    /// <summary>
    /// Returns a read-only snapshot of error messages currently recorded for <paramref name="propertyName"/>.
    /// </summary>
    public IReadOnlyList<string> GetPropertyErrors(string propertyName)
    {
        if (string.IsNullOrEmpty(propertyName))
            return Array.Empty<string>();

        if (_errors.TryGetValue(propertyName, out List<string>? list) && list.Count > 0)
            return list.ToArray();

        return Array.Empty<string>();
    }

    /// <summary>
    /// Sets a single validation error message for <paramref name="propertyName"/>, or clears errors for
    /// <paramref name="propertyName"/> when <paramref name="message"/> is null or whitespace.
    /// </summary>
    public void SetError(string propertyName, string? message)
    {
        string key = propertyName ?? string.Empty;
        if (string.IsNullOrWhiteSpace(message))
        {
            ClearErrors(key);
            return;
        }

        if (_errors.TryGetValue(key, out List<string>? existing) &&
            existing.Count == 1 &&
            string.Equals(existing[0], message, StringComparison.Ordinal))
        {
            return;
        }

        bool hadErrors = _errors.Count > 0;
        _errors[key] = new List<string> { message! };
        OnErrorsChanged(key);

        if (!hadErrors)
            OnPropertyChanged(nameof(HasErrors));
    }

    /// <summary>
    /// Appends an additional validation error message for <paramref name="propertyName"/> if not already recorded.
    /// </summary>
    public void AddError(string propertyName, string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        string key = propertyName ?? string.Empty;
        bool hadErrors = _errors.Count > 0;

        if (!_errors.TryGetValue(key, out List<string>? list))
        {
            list = new List<string> { message };
            _errors[key] = list;
        }
        else
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], message, StringComparison.Ordinal))
                    return;
            }

            list.Add(message);
        }

        OnErrorsChanged(key);
        if (!hadErrors)
            OnPropertyChanged(nameof(HasErrors));
    }

    /// <summary>
    /// Replaces all error messages for <paramref name="propertyName"/> with <paramref name="messages"/>.
    /// </summary>
    public void SetErrors(string propertyName, IEnumerable<string>? messages)
    {
        string key = propertyName ?? string.Empty;
        if (messages == null)
        {
            ClearErrors(key);
            return;
        }

        var next = new List<string>();
        foreach (string msg in messages)
        {
            if (!string.IsNullOrWhiteSpace(msg))
                next.Add(msg);
        }

        if (next.Count == 0)
        {
            ClearErrors(key);
            return;
        }

        if (_errors.TryGetValue(key, out List<string>? existing) && existing.Count == next.Count)
        {
            bool identical = true;
            for (int i = 0; i < existing.Count; i++)
            {
                if (!string.Equals(existing[i], next[i], StringComparison.Ordinal))
                {
                    identical = false;
                    break;
                }
            }

            if (identical)
                return;
        }

        bool hadErrors = _errors.Count > 0;
        _errors[key] = next;
        OnErrorsChanged(key);

        if (!hadErrors)
            OnPropertyChanged(nameof(HasErrors));
    }

    /// <summary>
    /// Applies a <see cref="MacValidationResult"/> to <paramref name="propertyName"/>, setting an error
    /// when invalid or clearing errors when valid.
    /// </summary>
    public void SetValidationResult(string propertyName, MacValidationResult? result)
    {
        if (result == null || result.IsValid)
        {
            ClearErrors(propertyName);
            return;
        }

        SetError(propertyName, string.IsNullOrWhiteSpace(result.Message) ? "Invalid value." : result.Message);
    }

    /// <summary>
    /// Clears validation errors for <paramref name="propertyName"/>, or clears all recorded property errors
    /// when <paramref name="propertyName"/> is null or empty.
    /// </summary>
    public void ClearErrors(string? propertyName = null)
    {
        if (string.IsNullOrEmpty(propertyName))
        {
            if (_errors.Count == 0)
                return;

            string[] keys = new string[_errors.Count];
            _errors.Keys.CopyTo(keys, 0);
            _errors.Clear();

            for (int i = 0; i < keys.Length; i++)
                OnErrorsChanged(keys[i]);

            OnPropertyChanged(nameof(HasErrors));
            return;
        }

        if (!_errors.Remove(propertyName!))
            return;

        OnErrorsChanged(propertyName!);
        if (_errors.Count == 0)
            OnPropertyChanged(nameof(HasErrors));
    }

    /// <summary>
    /// Raises <see cref="ErrorsChanged"/> for <paramref name="propertyName"/>.
    /// </summary>
    protected virtual void OnErrorsChanged([CallerMemberName] string? propertyName = null)
    {
        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propertyName ?? string.Empty));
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
    /// Automatically marshals notifications raised on background threads onto the UI thread via
    /// <see cref="MacDispatcher.Post(Action)"/> when bound, while executing synchronously on the UI thread
    /// or in headless mode.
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

        return new PropertySubscription(source, propertyName ?? string.Empty, handler);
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

    /// <summary>
    /// Binds a <see cref="MacSegmentedControl.SelectedIndex"/> property one-way (or loop-safe two-way
    /// when <paramref name="setter"/> is provided) to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindSelectedIndex<TSource>(
        this MacSegmentedControl segmentedControl,
        TSource source,
        string propertyName,
        Func<TSource, int> getter,
        Action<TSource, int>? setter = null)
        where TSource : INotifyPropertyChanged
    {
        if (segmentedControl == null) throw new ArgumentNullException(nameof(segmentedControl));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        bool syncing = false;
        void SyncToControl()
        {
            if (syncing) return;
            syncing = true;
            try
            {
                segmentedControl.SelectedIndex = getter(source);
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

        Action<int> onChanged = index =>
        {
            if (syncing) return;
            syncing = true;
            try
            {
                setter(source, index);
            }
            finally
            {
                syncing = false;
            }

            if (segmentedControl.SelectedIndex != getter(source))
            {
                SyncToControl();
            }
        };

        segmentedControl.SelectedIndexChanged += onChanged;
        return new ActionDisposable(() =>
        {
            segmentedControl.SelectedIndexChanged -= onChanged;
            sourceSub.Dispose();
        });
    }

    /// <summary>
    /// Binds a <see cref="MacNumericUpDown.Value"/> property one-way (or loop-safe two-way
    /// when <paramref name="setter"/> is provided) to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindValue<TSource>(
        this MacNumericUpDown numericUpDown,
        TSource source,
        string propertyName,
        Func<TSource, double> getter,
        Action<TSource, double>? setter = null)
        where TSource : INotifyPropertyChanged
    {
        if (numericUpDown == null) throw new ArgumentNullException(nameof(numericUpDown));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        bool syncing = false;
        void SyncToControl()
        {
            if (syncing) return;
            syncing = true;
            try
            {
                numericUpDown.Value = getter(source);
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

            if (!MathHelper.Approximately(numericUpDown.Value, getter(source), 1e-9))
            {
                SyncToControl();
            }
        };

        numericUpDown.ValueChanged += onChanged;
        return new ActionDisposable(() =>
        {
            numericUpDown.ValueChanged -= onChanged;
            sourceSub.Dispose();
        });
    }

    /// <summary>
    /// Binds a <see cref="MacPopUpButton.SelectedIndex"/> property one-way (or loop-safe two-way
    /// when <paramref name="setter"/> is provided) to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindSelectedIndex<TSource>(
        this MacPopUpButton popUpButton,
        TSource source,
        string propertyName,
        Func<TSource, int> getter,
        Action<TSource, int>? setter = null)
        where TSource : INotifyPropertyChanged
    {
        if (popUpButton == null) throw new ArgumentNullException(nameof(popUpButton));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        bool syncing = false;
        void SyncToControl()
        {
            if (syncing) return;
            syncing = true;
            try
            {
                popUpButton.SelectedIndex = getter(source);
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

        Action<MacSelectOption?> onChanged = _ =>
        {
            if (syncing) return;
            syncing = true;
            try
            {
                setter(source, popUpButton.SelectedIndex);
            }
            finally
            {
                syncing = false;
            }

            if (popUpButton.SelectedIndex != getter(source))
            {
                SyncToControl();
            }
        };

        popUpButton.SelectionChanged += onChanged;
        return new ActionDisposable(() =>
        {
            popUpButton.SelectionChanged -= onChanged;
            sourceSub.Dispose();
        });
    }

    /// <summary>
    /// Binds a <see cref="MacComboBox"/>'s <see cref="MacPopUpButton.SelectedIndex"/> property one-way (or loop-safe two-way
    /// when <paramref name="setter"/> is provided) to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindSelectedIndex<TSource>(
        this MacComboBox comboBox,
        TSource source,
        string propertyName,
        Func<TSource, int> getter,
        Action<TSource, int>? setter = null)
        where TSource : INotifyPropertyChanged
    {
        if (comboBox == null) throw new ArgumentNullException(nameof(comboBox));
        return BindSelectedIndex((MacPopUpButton)comboBox, source, propertyName, getter, setter);
    }

    /// <summary>
    /// Binds a <see cref="MacEditableComboBox.SelectedIndex"/> property one-way (or loop-safe two-way
    /// when <paramref name="setter"/> is provided) to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindSelectedIndex<TSource>(
        this MacEditableComboBox comboBox,
        TSource source,
        string propertyName,
        Func<TSource, int> getter,
        Action<TSource, int>? setter = null)
        where TSource : INotifyPropertyChanged
    {
        if (comboBox == null) throw new ArgumentNullException(nameof(comboBox));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        bool syncing = false;
        void SyncToControl()
        {
            if (syncing) return;
            syncing = true;
            try
            {
                comboBox.SelectedIndex = getter(source);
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

        Action<MacSelectOption?> onChanged = _ =>
        {
            if (syncing) return;
            syncing = true;
            try
            {
                setter(source, comboBox.SelectedIndex);
            }
            finally
            {
                syncing = false;
            }

            if (comboBox.SelectedIndex != getter(source))
            {
                SyncToControl();
            }
        };

        comboBox.SelectionChanged += onChanged;
        return new ActionDisposable(() =>
        {
            comboBox.SelectionChanged -= onChanged;
            sourceSub.Dispose();
        });
    }

    /// <summary>
    /// Binds a <see cref="MacEditableComboBox.Text"/> property one-way (or loop-safe two-way
    /// when <paramref name="setter"/> is provided) to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindText<TSource>(
        this MacEditableComboBox comboBox,
        TSource source,
        string propertyName,
        Func<TSource, string?> getter,
        Action<TSource, string>? setter = null)
        where TSource : INotifyPropertyChanged
    {
        if (comboBox == null) throw new ArgumentNullException(nameof(comboBox));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        bool syncing = false;
        void SyncToControl()
        {
            if (syncing) return;
            syncing = true;
            try
            {
                comboBox.Text = getter(source) ?? string.Empty;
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

        Action<string> onChanged = text =>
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
            if (!string.Equals(comboBox.Text, currentSource, StringComparison.Ordinal))
            {
                SyncToControl();
            }
        };

        comboBox.TextChanged += onChanged;
        return new ActionDisposable(() =>
        {
            comboBox.TextChanged -= onChanged;
            sourceSub.Dispose();
        });
    }

    /// <summary>
    /// Binds a <see cref="MacDatePicker.SelectedDate"/> property one-way (or loop-safe two-way
    /// when <paramref name="setter"/> is provided) to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindSelectedDate<TSource>(
        this MacDatePicker datePicker,
        TSource source,
        string propertyName,
        Func<TSource, DateTime> getter,
        Action<TSource, DateTime>? setter = null)
        where TSource : INotifyPropertyChanged
    {
        if (datePicker == null) throw new ArgumentNullException(nameof(datePicker));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        bool syncing = false;
        void SyncToControl()
        {
            if (syncing) return;
            syncing = true;
            try
            {
                datePicker.SelectedDate = getter(source);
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

        Action<DateTime> onChanged = date =>
        {
            if (syncing) return;
            syncing = true;
            try
            {
                setter(source, date);
            }
            finally
            {
                syncing = false;
            }

            if (datePicker.SelectedDate.Date != getter(source).Date)
            {
                SyncToControl();
            }
        };

        datePicker.SelectedDateChanged += onChanged;
        return new ActionDisposable(() =>
        {
            datePicker.SelectedDateChanged -= onChanged;
            sourceSub.Dispose();
        });
    }

    /// <summary>
    /// Binds a <see cref="MacColorWell.Color"/> property one-way (or loop-safe two-way
    /// when <paramref name="setter"/> is provided) to <paramref name="source"/>.
    /// </summary>
    public static IDisposable BindColor<TSource>(
        this MacColorWell colorWell,
        TSource source,
        string propertyName,
        Func<TSource, MacColor> getter,
        Action<TSource, MacColor>? setter = null)
        where TSource : INotifyPropertyChanged
    {
        if (colorWell == null) throw new ArgumentNullException(nameof(colorWell));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (getter == null) throw new ArgumentNullException(nameof(getter));

        bool syncing = false;
        void SyncToControl()
        {
            if (syncing) return;
            syncing = true;
            try
            {
                colorWell.Color = getter(source);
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

        Action<MacColor> onChanged = color =>
        {
            if (syncing) return;
            syncing = true;
            try
            {
                setter(source, color);
            }
            finally
            {
                syncing = false;
            }

            if (colorWell.Color != getter(source))
            {
                SyncToControl();
            }
        };

        colorWell.ColorChanged += onChanged;
        return new ActionDisposable(() =>
        {
            colorWell.ColorChanged -= onChanged;
            sourceSub.Dispose();
        });
    }

    /// <summary>
    /// Binds <see cref="INotifyDataErrorInfo"/> validation errors for <paramref name="propertyName"/>
    /// on <paramref name="source"/> directly to an <see cref="IMacValidatable"/> control or field.
    /// </summary>
    public static IDisposable BindValidation(
        this IMacValidatable control,
        INotifyDataErrorInfo source,
        string propertyName)
    {
        if (control == null) throw new ArgumentNullException(nameof(control));
        if (source == null) throw new ArgumentNullException(nameof(source));

        return BindValidationMarshaled(source, propertyName, result => control.ValidationState = result);
    }

    /// <summary>
    /// Binds <see cref="INotifyDataErrorInfo"/> validation errors for <paramref name="propertyName"/>
    /// on <paramref name="source"/> directly to <see cref="MacTextField.Validation"/>.
    /// </summary>
    public static IDisposable BindValidation(
        this MacTextField field,
        INotifyDataErrorInfo source,
        string propertyName)
    {
        if (field == null) throw new ArgumentNullException(nameof(field));
        if (source == null) throw new ArgumentNullException(nameof(source));

        return BindValidationMarshaled(source, propertyName, result => field.Validation = result);
    }

    /// <summary>
    /// Binds <see cref="INotifyDataErrorInfo"/> validation errors for <paramref name="propertyName"/>
    /// on <paramref name="source"/> directly to <see cref="MacTextArea.Validation"/>.
    /// </summary>
    public static IDisposable BindValidation(
        this MacTextArea textArea,
        INotifyDataErrorInfo source,
        string propertyName)
    {
        if (textArea == null) throw new ArgumentNullException(nameof(textArea));
        if (source == null) throw new ArgumentNullException(nameof(source));

        return BindValidationMarshaled(source, propertyName, result => textArea.Validation = result);
    }

    /// <summary>
    /// Binds <see cref="INotifyDataErrorInfo"/> validation errors for <paramref name="propertyName"/>
    /// on <paramref name="source"/> directly to <see cref="MacNumericUpDown.Validation"/>.
    /// </summary>
    public static IDisposable BindValidation(
        this MacNumericUpDown numericUpDown,
        INotifyDataErrorInfo source,
        string propertyName)
    {
        if (numericUpDown == null) throw new ArgumentNullException(nameof(numericUpDown));
        if (source == null) throw new ArgumentNullException(nameof(source));

        return BindValidationMarshaled(source, propertyName, result => numericUpDown.Validation = result);
    }

    /// <summary>
    /// Binds <see cref="INotifyDataErrorInfo"/> validation errors for <paramref name="propertyName"/>
    /// on <paramref name="source"/> directly to <see cref="MacOtpInput.Validation"/>.
    /// </summary>
    public static IDisposable BindValidation(
        this MacOtpInput otpInput,
        INotifyDataErrorInfo source,
        string propertyName)
    {
        if (otpInput == null) throw new ArgumentNullException(nameof(otpInput));
        if (source == null) throw new ArgumentNullException(nameof(source));

        return BindValidationMarshaled(source, propertyName, result => otpInput.Validation = result);
    }

    private static IDisposable BindValidationMarshaled(
        INotifyDataErrorInfo source,
        string propertyName,
        Action<MacValidationResult> applyResult)
    {
        int disposed = 0;
        IDisposable inner = MacDataErrorInfoBinder.Bind(
            source,
            propertyName,
            result =>
            {
                if (Volatile.Read(ref disposed) != 0)
                    return;

                if (MacDispatcher.IsBound && !MacDispatcher.CheckAccess())
                {
                    MacDispatcher.Post(() =>
                    {
                        if (Volatile.Read(ref disposed) == 0)
                            applyResult(result);
                    });
                    return;
                }

                applyResult(result);
            });

        return new ActionDisposable(() =>
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
                inner.Dispose();
        });
    }

    private sealed class PropertySubscription : IDisposable
    {
        private INotifyPropertyChanged? _source;
        private readonly string _targetProperty;
        private readonly Action _handler;
        private readonly PropertyChangedEventHandler _listener;
        private readonly Action _invokeIfNotDisposed;
        private int _disposed;

        public PropertySubscription(INotifyPropertyChanged source, string targetProperty, Action handler)
        {
            _source = source;
            _targetProperty = targetProperty;
            _handler = handler;
            _listener = OnPropertyChanged;
            _invokeIfNotDisposed = InvokeIfNotDisposed;
            source.PropertyChanged += _listener;
        }

        private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (Volatile.Read(ref _disposed) != 0)
                return;

            if (_targetProperty.Length != 0 &&
                !string.IsNullOrEmpty(e.PropertyName) &&
                !string.Equals(e.PropertyName, _targetProperty, StringComparison.Ordinal))
            {
                return;
            }

            if (MacDispatcher.IsBound && !MacDispatcher.CheckAccess())
            {
                MacDispatcher.Post(_invokeIfNotDisposed);
                return;
            }

            _handler();
        }

        private void InvokeIfNotDisposed()
        {
            if (Volatile.Read(ref _disposed) == 0)
                _handler();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            INotifyPropertyChanged? source = Interlocked.Exchange(ref _source, null);
            if (source != null)
                source.PropertyChanged -= _listener;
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

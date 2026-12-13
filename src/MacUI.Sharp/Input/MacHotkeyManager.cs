using System.Globalization;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;

namespace MacUI.Sharp.Input;

/// <summary>
/// Manages window-scoped keyboard shortcut bindings (<see cref="MacKeyGesture"/>) with deterministic
/// disposable registration, named replacement/unregistration, and safe dispatch during key-down routing.
/// </summary>
public sealed class MacHotkeyManager
{
    private readonly object _sync = new();
    private readonly List<HotkeyEntry> _entries = new();
    private long _nextId;
    private long _nextToken;

    /// <summary>
    /// Gets the number of currently active hotkey registrations.
    /// </summary>
    public int RegisteredCount
    {
        get
        {
            lock (_sync)
                return _entries.Count;
        }
    }

    /// <summary>
    /// Registers a keyboard shortcut handler for the specified <paramref name="key"/> and <paramref name="modifiers"/>.
    /// Disposing the returned handle unregisters this binding deterministically.
    /// </summary>
    public IDisposable Register(
        MacKey key,
        MacKeyModifiers modifiers,
        Action handler,
        string? id = null)
    {
        return Register(new MacKeyGesture(key, modifiers), handler, id);
    }

    /// <summary>
    /// Registers a keyboard shortcut handler for the specified <paramref name="gesture"/>.
    /// If an entry with the same <paramref name="id"/> already exists, it is replaced.
    /// Disposing the returned handle unregisters this binding deterministically.
    /// </summary>
    public IDisposable Register(
        MacKeyGesture gesture,
        Action handler,
        string? id = null)
    {
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));
        if (gesture.IsEmpty)
            throw new ArgumentException("Hotkey gesture must specify a valid MacKey.", nameof(gesture));

        string resolvedId = !string.IsNullOrWhiteSpace(id)
            ? id!.Trim()
            : "hotkey-" + Interlocked.Increment(ref _nextId).ToString(CultureInfo.InvariantCulture);

        long token = Interlocked.Increment(ref _nextToken);
        var entry = new HotkeyEntry(resolvedId, token, gesture, handler);

        lock (_sync)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_entries[i].Id, resolvedId, StringComparison.Ordinal))
                    _entries.RemoveAt(i);
            }

            _entries.Add(entry);
        }

        return new RegistrationHandle(this, token);
    }

    /// <summary>
    /// Unregisters the hotkey with the specified identifier.
    /// Returns <see langword="true"/> if a matching registration was removed.
    /// </summary>
    public bool Unregister(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        string targetId = id.Trim();
        lock (_sync)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_entries[i].Id, targetId, StringComparison.Ordinal))
                {
                    _entries.RemoveAt(i);
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Removes all registered hotkeys.
    /// </summary>
    public void Clear()
    {
        lock (_sync)
            _entries.Clear();
    }

    /// <summary>
    /// Attempts to dispatch a matching registered hotkey for <paramref name="e"/>.
    /// When a match is found, invokes the most recently registered handler, marks
    /// <see cref="MacKeyEventArgs.Handled"/> as <see langword="true"/>, and returns <see langword="true"/>.
    /// </summary>
    public bool TryHandle(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || e.Key == MacKey.Unknown)
            return false;

        MacKeyGesture incoming = new(e.Key, e.Modifiers);
        Action? matchedHandler = null;

        lock (_sync)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (_entries[i].Gesture == incoming)
                {
                    matchedHandler = _entries[i].Handler;
                    break;
                }
            }
        }

        if (matchedHandler == null)
            return false;

        matchedHandler();
        e.Handled = true;
        return true;
    }

    private void UnregisterByToken(long token)
    {
        lock (_sync)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (_entries[i].Token == token)
                {
                    _entries.RemoveAt(i);
                    break;
                }
            }
        }
    }

    private sealed class HotkeyEntry
    {
        public HotkeyEntry(string id, long token, MacKeyGesture gesture, Action handler)
        {
            Id = id;
            Token = token;
            Gesture = gesture;
            Handler = handler;
        }

        public string Id { get; }
        public long Token { get; }
        public MacKeyGesture Gesture { get; }
        public Action Handler { get; }
    }

    private sealed class RegistrationHandle : IDisposable
    {
        private MacHotkeyManager? _owner;
        private readonly long _token;

        public RegistrationHandle(MacHotkeyManager owner, long token)
        {
            _owner = owner;
            _token = token;
        }

        public void Dispose()
        {
            MacHotkeyManager? owner = Interlocked.Exchange(ref _owner, null);
            owner?.UnregisterByToken(_token);
        }
    }
}

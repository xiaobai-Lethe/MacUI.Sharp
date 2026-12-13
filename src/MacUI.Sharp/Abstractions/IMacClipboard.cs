namespace MacUI.Sharp.Abstractions;

/// <summary>
/// Cross-platform clipboard abstraction implemented by Win32, Linux X11, and headless test hosts.
/// </summary>
public interface IMacClipboard
{
    string? GetText();
    void SetText(string text);
    bool ContainsText();
    void Clear();
}

/// <summary>
/// Thread-safe in-memory clipboard used as default fallback and in headless unit tests.
/// </summary>
public sealed class InMemoryClipboard : IMacClipboard
{
    private readonly object _sync = new();
    private string? _text;

    public string? GetText()
    {
        lock (_sync)
            return _text;
    }

    public void SetText(string text)
    {
        lock (_sync)
            _text = text ?? string.Empty;
    }

    public bool ContainsText()
    {
        lock (_sync)
            return !string.IsNullOrEmpty(_text);
    }

    public void Clear()
    {
        lock (_sync)
            _text = null;
    }
}

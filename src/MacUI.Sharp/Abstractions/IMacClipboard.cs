using MacUI.Sharp.Primitives;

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
/// Thread-safe in-memory rich clipboard used as default fallback and in headless unit tests.
/// </summary>
public sealed class InMemoryClipboard : IRichClipboard
{
    private readonly object _sync = new();
    private MacDataObject? _data;

    public string? GetText()
    {
        lock (_sync)
            return _data?.Text;
    }

    public void SetText(string text)
    {
        lock (_sync)
            _data = MacDataObject.FromText(text ?? string.Empty);
    }

    public bool ContainsText()
    {
        lock (_sync)
            return !string.IsNullOrEmpty(_data?.Text);
    }

    public MacDataObject? GetDataObject()
    {
        lock (_sync)
            return _data?.Clone();
    }

    public void SetDataObject(MacDataObject data)
    {
        if (data == null)
        {
            Clear();
            return;
        }

        lock (_sync)
            _data = data.Clone();
    }

    public MacImageSource? GetImage()
    {
        lock (_sync)
            return _data?.Image;
    }

    public void SetImage(MacImageSource image)
    {
        if (image == null)
        {
            Clear();
            return;
        }

        lock (_sync)
            _data = MacDataObject.FromImage(image);
    }

    public IReadOnlyList<string>? GetFiles()
    {
        lock (_sync)
        {
            IReadOnlyList<string>? files = _data?.Files;
            return files != null ? new List<string>(files) : null;
        }
    }

    public void SetFiles(IEnumerable<string> paths)
    {
        if (paths == null)
        {
            Clear();
            return;
        }

        lock (_sync)
            _data = MacDataObject.FromFiles(paths);
    }

    public string? GetHtml()
    {
        lock (_sync)
            return _data?.Html;
    }

    public void SetHtml(string html, string? plainTextFallback = null)
    {
        lock (_sync)
        {
            _data = new MacDataObject
            {
                Html = html ?? string.Empty,
                Text = plainTextFallback ?? html ?? string.Empty
            };
        }
    }

    public bool ContainsImage()
    {
        lock (_sync)
            return _data?.Image != null;
    }

    public bool ContainsFiles()
    {
        lock (_sync)
            return _data?.Files != null && _data.Files.Count > 0;
    }

    public bool ContainsHtml()
    {
        lock (_sync)
            return !string.IsNullOrEmpty(_data?.Html);
    }

    public void Clear()
    {
        lock (_sync)
            _data = null;
    }
}

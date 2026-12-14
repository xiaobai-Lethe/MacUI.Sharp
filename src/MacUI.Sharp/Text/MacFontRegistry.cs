using System;
using System.Collections.Generic;
using System.IO;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Text;

/// <summary>
/// Immutable descriptor for a custom or embedded font registered with <see cref="MacFontRegistry"/>.
/// </summary>
public sealed class MacRegisteredFont
{
    public MacRegisteredFont(
        string id,
        byte[] data,
        string? aliasFamily = null,
        MacFontWeight? weightOverride = null,
        MacFontSlant? slantOverride = null)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Font registration ID cannot be empty.", nameof(id));
        if (data == null || data.Length == 0)
            throw new ArgumentException("Font binary data cannot be empty.", nameof(data));

        Id = id;
        Data = data;
        AliasFamily = string.IsNullOrWhiteSpace(aliasFamily) ? null : aliasFamily!.Trim();
        WeightOverride = weightOverride;
        SlantOverride = slantOverride;
    }

    public string Id { get; }

    public byte[] Data { get; }

    public string? AliasFamily { get; }

    public MacFontWeight? WeightOverride { get; }

    public MacFontSlant? SlantOverride { get; }
}

/// <summary>
/// Thread-safe, NativeAOT-compatible registry for custom and embedded TTF/OTF/variable fonts.
/// Backends such as <c>MacUI.Sharp.Skia</c> automatically resolve fonts registered here before
/// querying OS system font managers.
/// </summary>
public static class MacFontRegistry
{
    private static readonly object Sync = new();
    private static readonly List<MacRegisteredFont> Entries = new();
    private static int _revision;

    /// <summary>
    /// Raised whenever a custom font is registered or unregistered.
    /// </summary>
    public static event Action<MacRegisteredFont?>? FontsChanged;

    /// <summary>
    /// Monotonically increasing revision counter incremented on every registration change.
    /// </summary>
    public static int Revision
    {
        get
        {
            lock (Sync)
                return _revision;
        }
    }

    /// <summary>
    /// Registers a custom font from raw TTF/OTF/TTC/WOFF binary bytes.
    /// </summary>
    public static MacRegisteredFont RegisterFont(
        byte[] fontBytes,
        string? aliasFamily = null,
        MacFontWeight? weightOverride = null,
        MacFontSlant? slantOverride = null)
    {
        if (fontBytes == null || fontBytes.Length == 0)
            throw new ArgumentException("Font data cannot be null or empty.", nameof(fontBytes));

        byte[] copy = new byte[fontBytes.Length];
        Buffer.BlockCopy(fontBytes, 0, copy, 0, fontBytes.Length);

        var entry = new MacRegisteredFont(
            Guid.NewGuid().ToString("N"),
            copy,
            aliasFamily,
            weightOverride,
            slantOverride);

        lock (Sync)
        {
            Entries.Add(entry);
            _revision++;
        }

        FontsChanged?.Invoke(entry);
        return entry;
    }

    /// <summary>
    /// Registers a custom font by reading all bytes from <paramref name="fontStream"/>.
    /// </summary>
    public static MacRegisteredFont RegisterFont(
        Stream fontStream,
        string? aliasFamily = null,
        MacFontWeight? weightOverride = null,
        MacFontSlant? slantOverride = null)
    {
        if (fontStream == null)
            throw new ArgumentNullException(nameof(fontStream));

        using var ms = new MemoryStream();
        fontStream.CopyTo(ms);
        return RegisterFont(ms.ToArray(), aliasFamily, weightOverride, slantOverride);
    }

    /// <summary>
    /// Registers a custom font from a local TTF/OTF file path.
    /// </summary>
    public static MacRegisteredFont RegisterFontFromFile(
        string filePath,
        string? aliasFamily = null,
        MacFontWeight? weightOverride = null,
        MacFontSlant? slantOverride = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Font file path cannot be empty.", nameof(filePath));

        byte[] bytes = File.ReadAllBytes(filePath);
        return RegisterFont(bytes, aliasFamily, weightOverride, slantOverride);
    }

    /// <summary>
    /// Returns a point-in-time snapshot of all registered custom fonts.
    /// </summary>
    public static IReadOnlyList<MacRegisteredFont> GetRegisteredFonts()
    {
        lock (Sync)
        {
            return Entries.Count == 0
                ? Array.Empty<MacRegisteredFont>()
                : Entries.ToArray();
        }
    }

    /// <summary>
    /// Unregisters a previously registered custom font by its <see cref="MacRegisteredFont.Id"/>.
    /// </summary>
    public static bool UnregisterFont(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        bool removed = false;
        lock (Sync)
        {
            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                if (string.Equals(Entries[i].Id, id, StringComparison.Ordinal))
                {
                    Entries.RemoveAt(i);
                    removed = true;
                }
            }

            if (removed)
                _revision++;
        }

        if (removed)
            FontsChanged?.Invoke(null);
        return removed;
    }

    /// <summary>
    /// Removes all registered custom fonts.
    /// </summary>
    public static void UnregisterAll()
    {
        bool hadAny;
        lock (Sync)
        {
            hadAny = Entries.Count > 0;
            if (hadAny)
            {
                Entries.Clear();
                _revision++;
            }
        }

        if (hadAny)
            FontsChanged?.Invoke(null);
    }
}

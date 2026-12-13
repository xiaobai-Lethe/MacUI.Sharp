using System.Runtime.InteropServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Native Windows Win32 clipboard implementation backed by <c>user32.dll</c> and <c>kernel32.dll</c>
/// (<c>CF_UNICODETEXT</c>), with retry handling for transient clipboard locks and an automatic
/// thread-safe in-memory fallback for headless or non-Windows execution.
/// </summary>
public sealed class Win32Clipboard : IMacClipboard
{
    private const int OpenRetryAttempts = 10;
    private const int OpenRetryDelayMs = 5;

    private readonly object _sync = new();
    private readonly IntPtr _ownerHwnd;
    private readonly InMemoryClipboard _fallback = new();
    private bool _usingFallback;

    /// <summary>
    /// Initializes a new <see cref="Win32Clipboard"/> not bound to a specific window handle.
    /// </summary>
    public Win32Clipboard()
        : this(IntPtr.Zero)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Win32Clipboard"/> associated with the specified Win32 window handle.
    /// </summary>
    public Win32Clipboard(IntPtr ownerHwnd)
    {
        _ownerHwnd = ownerHwnd;
    }

    /// <inheritdoc />
    public string? GetText()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows || _usingFallback)
                return _fallback.GetText();

            try
            {
                if (!Win32Native.IsClipboardFormatAvailable(Win32Native.CF_UNICODETEXT))
                    return null;

                if (!TryOpenClipboard())
                    return _fallback.GetText();

                try
                {
                    if (!Win32Native.IsClipboardFormatAvailable(Win32Native.CF_UNICODETEXT))
                        return null;

                    IntPtr dataHandle = Win32Native.GetClipboardData(Win32Native.CF_UNICODETEXT);
                    if (dataHandle == IntPtr.Zero)
                        return null;

                    IntPtr lockedPtr = Win32Native.GlobalLock(dataHandle);
                    if (lockedPtr == IntPtr.Zero)
                        return null;

                    try
                    {
                        ulong sizeBytes = Win32Native.GlobalSize(dataHandle).ToUInt64();
                        if (sizeBytes < sizeof(char))
                            return string.Empty;

                        int maxChars = (int)Math.Min((ulong)int.MaxValue, sizeBytes / sizeof(char));
                        return ReadNullTerminatedUtf16(lockedPtr, maxChars);
                    }
                    finally
                    {
                        Win32Native.GlobalUnlock(dataHandle);
                    }
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                return _fallback.GetText();
            }
        }
    }

    /// <inheritdoc />
    public void SetText(string text)
    {
        string safeText = text ?? string.Empty;

        lock (_sync)
        {
            _fallback.SetText(safeText);

            if (!PlatformInfo.IsWindows)
                return;

            try
            {
                if (!TryOpenClipboard())
                {
                    _usingFallback = true;
                    return;
                }

                try
                {
                    if (!Win32Native.EmptyClipboard())
                    {
                        _usingFallback = true;
                        return;
                    }

                    int charCount = safeText.Length + 1;
                    ulong byteCount = (ulong)charCount * sizeof(char);
                    IntPtr hGlobal = Win32Native.GlobalAlloc(Win32Native.GMEM_MOVEABLE, new UIntPtr(byteCount));
                    if (hGlobal == IntPtr.Zero)
                    {
                        _usingFallback = true;
                        return;
                    }

                    IntPtr lockedPtr = Win32Native.GlobalLock(hGlobal);
                    if (lockedPtr == IntPtr.Zero)
                    {
                        Win32Native.GlobalFree(hGlobal);
                        _usingFallback = true;
                        return;
                    }

                    try
                    {
                        char[] buffer = new char[charCount];
                        if (safeText.Length > 0)
                            safeText.CopyTo(0, buffer, 0, safeText.Length);
                        buffer[safeText.Length] = '\0';
                        Marshal.Copy(buffer, 0, lockedPtr, charCount);
                    }
                    finally
                    {
                        Win32Native.GlobalUnlock(hGlobal);
                    }

                    if (Win32Native.SetClipboardData(Win32Native.CF_UNICODETEXT, hGlobal) == IntPtr.Zero)
                    {
                        // OS did not take ownership of hGlobal; free it to prevent native memory leaks.
                        Win32Native.GlobalFree(hGlobal);
                        _usingFallback = true;
                        return;
                    }

                    _usingFallback = false;
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                _usingFallback = true;
            }
        }
    }

    /// <inheritdoc />
    public bool ContainsText()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows || _usingFallback)
                return _fallback.ContainsText();

            try
            {
                if (!Win32Native.IsClipboardFormatAvailable(Win32Native.CF_UNICODETEXT))
                    return false;

                return !string.IsNullOrEmpty(GetText());
            }
            catch
            {
                return _fallback.ContainsText();
            }
        }
    }

    /// <inheritdoc />
    public void Clear()
    {
        lock (_sync)
        {
            _fallback.Clear();

            if (!PlatformInfo.IsWindows)
                return;

            try
            {
                if (!TryOpenClipboard())
                {
                    _usingFallback = true;
                    return;
                }

                try
                {
                    Win32Native.EmptyClipboard();
                    _usingFallback = false;
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                _usingFallback = true;
            }
        }
    }

    private IntPtr ResolveOwnerHandle()
    {
        if (_ownerHwnd != IntPtr.Zero && Win32Native.IsWindow(_ownerHwnd))
            return _ownerHwnd;

        return IntPtr.Zero;
    }

    private bool TryOpenClipboard()
    {
        IntPtr owner = ResolveOwnerHandle();
        for (int attempt = 0; attempt < OpenRetryAttempts; attempt++)
        {
            if (Win32Native.OpenClipboard(owner))
                return true;

            // If a previously valid HWND became invalid concurrently, retry unbound.
            if (owner != IntPtr.Zero && !Win32Native.IsWindow(owner))
            {
                owner = IntPtr.Zero;
                if (Win32Native.OpenClipboard(IntPtr.Zero))
                    return true;
            }

            if (attempt + 1 < OpenRetryAttempts)
                Thread.Sleep(OpenRetryDelayMs);
        }

        return false;
    }

    private static unsafe string ReadNullTerminatedUtf16(IntPtr pointer, int maxChars)
    {
        char* chars = (char*)pointer.ToPointer();
        int length = 0;
        while (length < maxChars && chars[length] != '\0')
            length++;

        return length == 0 ? string.Empty : new string(chars, 0, length);
    }
}

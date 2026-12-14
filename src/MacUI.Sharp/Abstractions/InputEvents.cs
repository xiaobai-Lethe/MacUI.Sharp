using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Abstractions;

public enum MacPointerButton
{
    None = 0,
    Left = 1,
    Right = 2,
    Middle = 3,

    /// <summary>
    /// First auxiliary mouse side button (typically Back navigation).
    /// </summary>
    XButton1 = 4,

    /// <summary>
    /// Second auxiliary mouse side button (typically Forward navigation).
    /// </summary>
    XButton2 = 5
}

[Flags]
public enum MacKeyModifiers
{
    None = 0,
    Shift = 1 << 0,
    Control = 1 << 1,
    Alt = 1 << 2,
    Meta = 1 << 3
}

public enum MacKey
{
    Unknown = 0,
    Backspace,
    Tab,
    Enter,
    Escape,
    Space,
    Left,
    Up,
    Right,
    Down,
    Delete,
    Home,
    End,
    PageUp,
    PageDown,
    A, B, C, D, E, F, G, H, I, J, K, L, M,
    N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    D0, D1, D2, D3, D4, D5, D6, D7, D8, D9,
    F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    Minus, Equal, LeftBracket, RightBracket, Backslash,
    Semicolon, Quote, Comma, Period, Slash, Grave,

    // Extended function keys (F13-F24)
    F13 = 74,
    F14 = 75,
    F15 = 76,
    F16 = 77,
    F17 = 78,
    F18 = 79,
    F19 = 80,
    F20 = 81,
    F21 = 82,
    F22 = 83,
    F23 = 84,
    F24 = 85,

    // System & lock keys
    PrintScreen = 86,
    Pause = 87,
    CapsLock = 88,
    NumLock = 89,
    ScrollLock = 90,
    ContextMenu = 91,

    // Numpad keys
    Numpad0 = 92,
    Numpad1 = 93,
    Numpad2 = 94,
    Numpad3 = 95,
    Numpad4 = 96,
    Numpad5 = 97,
    Numpad6 = 98,
    Numpad7 = 99,
    Numpad8 = 100,
    Numpad9 = 101,
    NumpadAdd = 102,
    NumpadSubtract = 103,
    NumpadMultiply = 104,
    NumpadDivide = 105,
    NumpadDecimal = 106,
    NumpadEnter = 107,

    // Media & volume keys
    VolumeMute = 108,
    VolumeDown = 109,
    VolumeUp = 110,
    MediaPlayPause = 111,
    MediaStop = 112,
    MediaNext = 113,
    MediaPrevious = 114
}

public sealed class MacPointerEventArgs
{
    public MacPointerEventArgs(
        MacPoint position,
        MacPointerButton button = MacPointerButton.None,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        int clickCount = 1)
    {
        Position = position;
        Button = button;
        Modifiers = modifiers;
        ClickCount = clickCount;
    }

    public MacPoint Position { get; }
    public MacPointerButton Button { get; }
    public MacKeyModifiers Modifiers { get; }
    public int ClickCount { get; }
    public bool Handled { get; set; }
}

public sealed class MacScrollEventArgs
{
    public MacScrollEventArgs(
        MacPoint position,
        float deltaX,
        float deltaY,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        bool isPrecisionTouchpad = false)
    {
        Position = position;
        DeltaX = deltaX;
        DeltaY = deltaY;
        Modifiers = modifiers;
        IsPrecisionTouchpad = isPrecisionTouchpad;
    }

    public MacPoint Position { get; }
    public float DeltaX { get; }
    public float DeltaY { get; }
    public MacKeyModifiers Modifiers { get; }
    public bool IsPrecisionTouchpad { get; }
    public bool Handled { get; set; }
}

public sealed class MacKeyEventArgs
{
    public MacKeyEventArgs(MacKey key, MacKeyModifiers modifiers = MacKeyModifiers.None, bool isRepeat = false)
    {
        Key = key;
        Modifiers = modifiers;
        IsRepeat = isRepeat;
    }

    public MacKey Key { get; }
    public MacKeyModifiers Modifiers { get; }
    public bool IsRepeat { get; }
    public bool Handled { get; set; }
}

public sealed class MacTextInputEventArgs
{
    public MacTextInputEventArgs(string text)
    {
        Text = text ?? string.Empty;
    }

    public string Text { get; }
    public bool Handled { get; set; }
}

/// <summary>
/// Event payload representing an in-progress or finalized native IME (CJK) composition session.
/// </summary>
public sealed class MacImeCompositionEventArgs
{
    public MacImeCompositionEventArgs(
        string compositionText,
        int cursorIndex = 0,
        bool isActive = true,
        bool isCommitted = false)
    {
        CompositionText = compositionText ?? string.Empty;
        CursorIndex = cursorIndex < 0 ? 0 : cursorIndex;
        IsActive = isActive;
        IsCommitted = isCommitted;
    }

    /// <summary>
    /// Current pre-edit composition string (empty when composition is cleared or ended).
    /// </summary>
    public string CompositionText { get; }

    /// <summary>
    /// Caret offset inside <see cref="CompositionText"/>.
    /// </summary>
    public int CursorIndex { get; }

    /// <summary>
    /// <see langword="true"/> while an IME composition session is open and displaying pre-edit text.
    /// </summary>
    public bool IsActive { get; }

    /// <summary>
    /// <see langword="true"/> when the composition string has been finalized/committed to the target control.
    /// </summary>
    public bool IsCommitted { get; }

    /// <summary>
    /// Optional per-clause composition attributes (e.g. Win32 <c>GCS_COMPATTR</c> / <c>GCS_COMPCLAUSE</c>
    /// target-converted highlight segments for CJK IME rendering).
    /// </summary>
    public IReadOnlyList<MacImeClauseSpan> Clauses { get; init; } = Array.Empty<MacImeClauseSpan>();

    public bool Handled { get; set; }
}

/// <summary>
/// Semantic attribute for a character span inside an active IME pre-edit composition string.
/// Mirrors Win32 <c>ATTR_*</c> composition attribute values.
/// </summary>
public enum MacImeClauseAttribute
{
    Input = 0,
    TargetConverted = 1,
    Converted = 2,
    TargetNotConverted = 3,
    InputError = 4
}

/// <summary>
/// Describes a contiguous UTF-16 character span inside an active IME composition string and its conversion attribute.
/// </summary>
public readonly record struct MacImeClauseSpan(int StartIndex, int Length, MacImeClauseAttribute Attribute);

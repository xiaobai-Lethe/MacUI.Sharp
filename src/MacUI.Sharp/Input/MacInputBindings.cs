using System.Diagnostics;
using System.Windows.Input;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;

namespace MacUI.Sharp.Input;

/// <summary>
/// Represents a single-step keyboard shortcut (for example <c>Ctrl+S</c>) or a two-step keyboard chord
/// (for example <c>Ctrl+K, Ctrl+C</c>) composed of existing <see cref="MacKeyGesture"/> values.
/// </summary>
public sealed class MacKeyChord : IEquatable<MacKeyChord>
{
    /// <summary>
    /// Initializes a new keyboard chord with a required <paramref name="first"/> gesture and an optional
    /// <paramref name="second"/> gesture for two-step chord sequences.
    /// </summary>
    /// <param name="first">The first (or sole) keyboard gesture in the chord. Must specify a valid <see cref="MacKey"/>.</param>
    /// <param name="second">Optional second keyboard gesture for a two-step chord. When specified, must contain a valid <see cref="MacKey"/>.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="first"/> is empty, or when <paramref name="second"/> is provided and empty.</exception>
    public MacKeyChord(MacKeyGesture first, MacKeyGesture? second = null)
    {
        if (first.IsEmpty)
            throw new ArgumentException("The first gesture of a key chord must specify a valid MacKey.", nameof(first));
        if (second.HasValue && second.Value.IsEmpty)
            throw new ArgumentException("The second gesture of a key chord must specify a valid MacKey when provided.", nameof(second));

        First = first;
        Second = second;
    }

    /// <summary>
    /// Gets the first (or sole) <see cref="MacKeyGesture"/> in this chord.
    /// </summary>
    public MacKeyGesture First { get; }

    /// <summary>
    /// Gets the optional second <see cref="MacKeyGesture"/> in a two-step chord, or <see langword="null"/>
    /// for single-step shortcuts.
    /// </summary>
    public MacKeyGesture? Second { get; }

    /// <summary>
    /// Gets a value indicating whether this chord requires two sequential key gestures.
    /// </summary>
    public bool IsTwoStep => Second != null;

    /// <summary>
    /// Parses a single-step shortcut (for example <c>"Ctrl+S"</c>) or a two-step chord
    /// (for example <c>"Ctrl+K, Ctrl+C"</c>) into a <see cref="MacKeyChord"/>.
    /// </summary>
    /// <param name="chordText">Textual shortcut or two-step chord representation to parse.</param>
    /// <returns>The parsed <see cref="MacKeyChord"/> instance.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="chordText"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">Thrown when <paramref name="chordText"/> cannot be parsed into one or two valid key gestures.</exception>
    public static MacKeyChord Parse(string chordText)
    {
        if (chordText == null)
            throw new ArgumentNullException(nameof(chordText));

        if (!TryParse(chordText, out MacKeyChord? chord) || chord == null)
            throw new FormatException($"Invalid key chord '{chordText}'. Expected a shortcut such as 'Ctrl+S' or a two-step chord such as 'Ctrl+K, Ctrl+C'.");

        return chord;
    }

    /// <summary>
    /// Attempts to parse a single-step shortcut or two-step chord string without throwing.
    /// </summary>
    /// <param name="chordText">Textual shortcut or two-step chord representation to parse.</param>
    /// <param name="chord">When this method returns <see langword="true"/>, contains the parsed <see cref="MacKeyChord"/>; otherwise, <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="chordText"/> was successfully parsed; otherwise, <see langword="false"/>.</returns>
#if NET8_0_OR_GREATER
    public static bool TryParse(string? chordText, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out MacKeyChord? chord)
#else
    public static bool TryParse(string? chordText, out MacKeyChord? chord)
#endif
    {
        chord = null;
        if (string.IsNullOrWhiteSpace(chordText))
            return false;

        string trimmed = chordText!.Trim();
        if (!TrySplitChordSteps(trimmed, out string firstStep, out string? secondStep))
            return false;

        if (!TryParseGesture(firstStep, out MacKeyGesture first))
            return false;

        if (secondStep == null)
        {
            chord = new MacKeyChord(first);
            return true;
        }

        if (!TryParseGesture(secondStep, out MacKeyGesture second))
            return false;

        chord = new MacKeyChord(first, second);
        return true;
    }

    /// <summary>
    /// Formats this chord for display using cross-platform labels (for example <c>"Ctrl+S"</c> or <c>"Ctrl+K, Ctrl+C"</c>).
    /// </summary>
    /// <returns>The formatted display string for this chord.</returns>
    public string ToDisplayString() => ToDisplayString(macSymbols: false);

    /// <summary>
    /// Formats this chord for display using either Apple macOS glyphs (for example <c>"⌃K, ⌃C"</c>)
    /// or cross-platform textual labels (for example <c>"Ctrl+K, Ctrl+C"</c>).
    /// </summary>
    /// <param name="macSymbols">When <see langword="true"/>, uses macOS modifier/key glyphs; otherwise, uses cross-platform text labels.</param>
    /// <returns>The formatted display string for this chord.</returns>
    public string ToDisplayString(bool macSymbols)
    {
        string firstText = First.FormatDisplay(macSymbols);
        if (!Second.HasValue)
            return firstText;

        return firstText + ", " + Second.Value.FormatDisplay(macSymbols);
    }

    /// <summary>
    /// Returns the cross-platform display representation of this chord.
    /// </summary>
    /// <returns>The formatted chord string produced by <see cref="ToDisplayString()"/>.</returns>
    public override string ToString() => ToDisplayString();

    /// <summary>
    /// Determines whether this chord represents the same key gesture sequence as <paramref name="other"/>.
    /// </summary>
    /// <param name="other">Another <see cref="MacKeyChord"/> to compare with this instance.</param>
    /// <returns><see langword="true"/> if both chords have identical <see cref="First"/> and <see cref="Second"/> gestures; otherwise, <see langword="false"/>.</returns>
    public bool Equals(MacKeyChord? other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (other is null)
            return false;

        return First == other.First && Second == other.Second;
    }

    /// <summary>
    /// Determines whether the specified object is a <see cref="MacKeyChord"/> equal to this instance.
    /// </summary>
    /// <param name="obj">The object to compare with this instance.</param>
    /// <returns><see langword="true"/> if <paramref name="obj"/> is an equal <see cref="MacKeyChord"/>; otherwise, <see langword="false"/>.</returns>
    public override bool Equals(object? obj) => obj is MacKeyChord other && Equals(other);

    /// <summary>
    /// Returns a hash code computed from <see cref="First"/> and <see cref="Second"/>.
    /// </summary>
    /// <returns>A 32-bit signed integer hash code for this chord.</returns>
    public override int GetHashCode()
    {
        unchecked
        {
            int hash = 17;
            hash = (hash * 31) + First.GetHashCode();
            hash = (hash * 31) + (Second.HasValue ? Second.Value.GetHashCode() : 0);
            return hash;
        }
    }

    /// <summary>
    /// Determines whether two <see cref="MacKeyChord"/> instances represent the same chord.
    /// </summary>
    /// <param name="left">The first chord to compare.</param>
    /// <param name="right">The second chord to compare.</param>
    /// <returns><see langword="true"/> if both chords are equal; otherwise, <see langword="false"/>.</returns>
    public static bool operator ==(MacKeyChord? left, MacKeyChord? right) => Equals(left, right);

    /// <summary>
    /// Determines whether two <see cref="MacKeyChord"/> instances differ.
    /// </summary>
    /// <param name="left">The first chord to compare.</param>
    /// <param name="right">The second chord to compare.</param>
    /// <returns><see langword="true"/> if the chords are not equal; otherwise, <see langword="false"/>.</returns>
    public static bool operator !=(MacKeyChord? left, MacKeyChord? right) => !Equals(left, right);

    private static bool TrySplitChordSteps(string trimmed, out string firstStep, out string? secondStep)
    {
        firstStep = string.Empty;
        secondStep = null;

        if (trimmed.Length == 0)
            return false;

        int separatorIndex = -1;
        for (int i = 0; i < trimmed.Length; i++)
        {
            if (trimmed[i] != ',')
                continue;

            if (IsCommaKeyToken(trimmed, i, separatorIndex))
                continue;

            if (separatorIndex >= 0)
                return false;

            separatorIndex = i;
        }

        if (separatorIndex < 0)
        {
            firstStep = trimmed;
            return true;
        }

        firstStep = trimmed.Substring(0, separatorIndex).Trim();
        secondStep = trimmed.Substring(separatorIndex + 1).Trim();
        return firstStep.Length > 0 && secondStep.Length > 0;
    }

    private static bool IsCommaKeyToken(string text, int commaIndex, int existingSeparatorIndex)
    {
        int prev = commaIndex - 1;
        while (prev >= 0 && char.IsWhiteSpace(text[prev]))
            prev--;

        if (prev < 0)
            return text.Length == 1;

        if (existingSeparatorIndex >= 0 && prev == existingSeparatorIndex && commaIndex == text.Length - 1)
            return true;

        char prevChar = text[prev];
        return prevChar == '+' || prevChar == '⌘' || prevChar == '⌃' || prevChar == '⌥' || prevChar == '⇧';
    }

    private static bool TryParseGesture(string stepText, out MacKeyGesture gesture)
    {
        gesture = MacKeyGesture.Empty;
        if (string.IsNullOrWhiteSpace(stepText))
            return false;

        var tokens = new List<string>(4);
        if (!TrySplitGestureTokens(stepText, tokens))
            return false;

        MacKeyModifiers modifiers = MacKeyModifiers.None;
        MacKey key = MacKey.Unknown;

        for (int i = 0; i < tokens.Count; i++)
        {
            string token = tokens[i];

            int symbolIndex = 0;
            while (symbolIndex < token.Length && TryParseMacModifierSymbol(token[symbolIndex], out MacKeyModifiers symbolMod))
            {
                modifiers |= symbolMod;
                symbolIndex++;
            }

            if (symbolIndex > 0)
            {
                if (symbolIndex == token.Length)
                    continue;

                token = token.Substring(symbolIndex).Trim();
                if (token.Length == 0)
                    continue;
            }

            if (TryParseModifierToken(token, out MacKeyModifiers parsedModifier))
            {
                modifiers |= parsedModifier;
                continue;
            }

            if (key != MacKey.Unknown)
                return false;

            if (!TryParseKeyToken(token, out MacKey parsedKey))
                return false;

            key = parsedKey;
        }

        if (key == MacKey.Unknown)
            return false;

        gesture = new MacKeyGesture(key, modifiers);
        return true;
    }

    private static bool TrySplitGestureTokens(string stepText, List<string> tokens)
    {
        if (string.Equals(stepText, "+", StringComparison.Ordinal))
        {
            tokens.Add("+");
            return true;
        }

        int start = 0;
        for (int i = 0; i < stepText.Length; i++)
        {
            if (stepText[i] != '+')
                continue;

            if (i == stepText.Length - 1)
            {
                string beforeEnd = stepText.Substring(start, i - start).Trim();
                if (beforeEnd.Length == 0 && tokens.Count > 0)
                {
                    tokens.Add("+");
                    return true;
                }

                return false;
            }

            string segment = stepText.Substring(start, i - start).Trim();
            if (segment.Length == 0)
                return false;

            tokens.Add(segment);
            start = i + 1;
        }

        string last = stepText.Substring(start).Trim();
        if (last.Length == 0)
            return false;

        tokens.Add(last);
        return true;
    }

    private static bool TryParseMacModifierSymbol(char c, out MacKeyModifiers modifier)
    {
        switch (c)
        {
            case '⌘':
                modifier = MacKeyModifiers.Meta;
                return true;
            case '⌃':
                modifier = MacKeyModifiers.Control;
                return true;
            case '⌥':
                modifier = MacKeyModifiers.Alt;
                return true;
            case '⇧':
                modifier = MacKeyModifiers.Shift;
                return true;
            default:
                modifier = MacKeyModifiers.None;
                return false;
        }
    }

    private static bool TryParseModifierToken(string token, out MacKeyModifiers modifier)
    {
        switch (token.ToUpperInvariant())
        {
            case "CTRL":
            case "CONTROL":
            case "CTL":
            case "⌃":
                modifier = MacKeyModifiers.Control;
                return true;
            case "SHIFT":
            case "SHFT":
            case "⇧":
                modifier = MacKeyModifiers.Shift;
                return true;
            case "ALT":
            case "OPTION":
            case "OPT":
            case "MENU":
            case "⌥":
                modifier = MacKeyModifiers.Alt;
                return true;
            case "META":
            case "CMD":
            case "COMMAND":
            case "WIN":
            case "WINDOWS":
            case "SUPER":
            case "⌘":
                modifier = MacKeyModifiers.Meta;
                return true;
            default:
                modifier = MacKeyModifiers.None;
                return false;
        }
    }

    private static bool TryParseKeyToken(string token, out MacKey key)
    {
        switch (token.ToUpperInvariant())
        {
            case "BACKSPACE":
            case "BACK":
            case "BS":
            case "⌫":
                key = MacKey.Backspace;
                return true;
            case "TAB":
            case "⇥":
                key = MacKey.Tab;
                return true;
            case "ENTER":
            case "RETURN":
            case "RET":
            case "↩":
                key = MacKey.Enter;
                return true;
            case "ESCAPE":
            case "ESC":
            case "⎋":
                key = MacKey.Escape;
                return true;
            case "SPACE":
            case "SPACEBAR":
                key = MacKey.Space;
                return true;
            case "LEFT":
            case "LEFTARROW":
            case "←":
                key = MacKey.Left;
                return true;
            case "UP":
            case "UPARROW":
            case "↑":
                key = MacKey.Up;
                return true;
            case "RIGHT":
            case "RIGHTARROW":
            case "→":
                key = MacKey.Right;
                return true;
            case "DOWN":
            case "DOWNARROW":
            case "↓":
                key = MacKey.Down;
                return true;
            case "DELETE":
            case "DEL":
            case "⌦":
                key = MacKey.Delete;
                return true;
            case "HOME":
            case "↖":
                key = MacKey.Home;
                return true;
            case "END":
            case "↘":
                key = MacKey.End;
                return true;
            case "PAGEUP":
            case "PGUP":
            case "⇞":
                key = MacKey.PageUp;
                return true;
            case "PAGEDOWN":
            case "PGDN":
            case "⇟":
                key = MacKey.PageDown;
                return true;

            case "A": key = MacKey.A; return true;
            case "B": key = MacKey.B; return true;
            case "C": key = MacKey.C; return true;
            case "D": key = MacKey.D; return true;
            case "E": key = MacKey.E; return true;
            case "F": key = MacKey.F; return true;
            case "G": key = MacKey.G; return true;
            case "H": key = MacKey.H; return true;
            case "I": key = MacKey.I; return true;
            case "J": key = MacKey.J; return true;
            case "K": key = MacKey.K; return true;
            case "L": key = MacKey.L; return true;
            case "M": key = MacKey.M; return true;
            case "N": key = MacKey.N; return true;
            case "O": key = MacKey.O; return true;
            case "P": key = MacKey.P; return true;
            case "Q": key = MacKey.Q; return true;
            case "R": key = MacKey.R; return true;
            case "S": key = MacKey.S; return true;
            case "T": key = MacKey.T; return true;
            case "U": key = MacKey.U; return true;
            case "V": key = MacKey.V; return true;
            case "W": key = MacKey.W; return true;
            case "X": key = MacKey.X; return true;
            case "Y": key = MacKey.Y; return true;
            case "Z": key = MacKey.Z; return true;

            case "0": case "D0": key = MacKey.D0; return true;
            case "1": case "D1": key = MacKey.D1; return true;
            case "2": case "D2": key = MacKey.D2; return true;
            case "3": case "D3": key = MacKey.D3; return true;
            case "4": case "D4": key = MacKey.D4; return true;
            case "5": case "D5": key = MacKey.D5; return true;
            case "6": case "D6": key = MacKey.D6; return true;
            case "7": case "D7": key = MacKey.D7; return true;
            case "8": case "D8": key = MacKey.D8; return true;
            case "9": case "D9": key = MacKey.D9; return true;

            case "F1": key = MacKey.F1; return true;
            case "F2": key = MacKey.F2; return true;
            case "F3": key = MacKey.F3; return true;
            case "F4": key = MacKey.F4; return true;
            case "F5": key = MacKey.F5; return true;
            case "F6": key = MacKey.F6; return true;
            case "F7": key = MacKey.F7; return true;
            case "F8": key = MacKey.F8; return true;
            case "F9": key = MacKey.F9; return true;
            case "F10": key = MacKey.F10; return true;
            case "F11": key = MacKey.F11; return true;
            case "F12": key = MacKey.F12; return true;

            case "-":
            case "MINUS":
            case "OEMMINUS":
            case "SUBTRACT":
                key = MacKey.Minus;
                return true;
            case "=":
            case "EQUAL":
            case "EQUALS":
            case "+":
            case "PLUS":
            case "OEMPLUS":
                key = MacKey.Equal;
                return true;
            case "[":
            case "LEFTBRACKET":
            case "OPENBRACKET":
            case "OEMOPENBRACKETS":
                key = MacKey.LeftBracket;
                return true;
            case "]":
            case "RIGHTBRACKET":
            case "CLOSEBRACKET":
            case "OEMCLOSEBRACKETS":
                key = MacKey.RightBracket;
                return true;
            case "\\":
            case "BACKSLASH":
            case "OEMBACKSLASH":
            case "OEMPIPE":
                key = MacKey.Backslash;
                return true;
            case ";":
            case "SEMICOLON":
            case "OEMSEMICOLON":
                key = MacKey.Semicolon;
                return true;
            case "'":
            case "QUOTE":
            case "APOSTROPHE":
            case "OEMQUOTES":
                key = MacKey.Quote;
                return true;
            case ",":
            case "COMMA":
            case "OEMCOMMA":
                key = MacKey.Comma;
                return true;
            case ".":
            case "PERIOD":
            case "DOT":
            case "OEMPERIOD":
                key = MacKey.Period;
                return true;
            case "/":
            case "SLASH":
            case "OEMQUESTION":
                key = MacKey.Slash;
                return true;
            case "`":
            case "~":
            case "GRAVE":
            case "BACKTICK":
            case "TILDE":
            case "OEMTILDE":
                key = MacKey.Grave;
                return true;

            default:
                key = MacKey.Unknown;
                return false;
        }
    }
}

/// <summary>
/// Base class for declarative input-to-command bindings (<see cref="MacKeyBinding"/> and <see cref="MacMouseBinding"/>).
/// </summary>
public abstract class MacInputBinding
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacInputBinding"/>.
    /// </summary>
    protected MacInputBinding()
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="MacInputBinding"/> with an optional command and parameter.
    /// </summary>
    /// <param name="command">Optional <see cref="ICommand"/> invoked when this binding matches.</param>
    /// <param name="commandParameter">Optional parameter passed to <see cref="ICommand.CanExecute"/> and <see cref="ICommand.Execute"/>.</param>
    protected MacInputBinding(ICommand? command, object? commandParameter = null)
    {
        Command = command;
        CommandParameter = commandParameter;
    }

    /// <summary>
    /// Gets or sets the <see cref="ICommand"/> invoked when this input binding matches.
    /// </summary>
    public ICommand? Command { get; set; }

    /// <summary>
    /// Gets or sets the optional parameter passed to <see cref="ICommand.CanExecute"/> and <see cref="ICommand.Execute"/>.
    /// </summary>
    public object? CommandParameter { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this binding participates in input dispatch.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Attempts to execute <see cref="Command"/> using <see cref="CommandParameter"/> (or <paramref name="fallbackParameter"/>
    /// when <see cref="CommandParameter"/> is <see langword="null"/>) if this binding is enabled and
    /// <see cref="ICommand.CanExecute"/> returns <see langword="true"/>.
    /// </summary>
    /// <param name="fallbackParameter">Optional parameter used when <see cref="CommandParameter"/> is <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the command was executed; otherwise, <see langword="false"/>.</returns>
    public bool TryExecute(object? fallbackParameter = null)
    {
        if (!IsEnabled)
            return false;

        ICommand? command = Command;
        if (command == null)
            return false;

        object? parameter = CommandParameter ?? fallbackParameter;
        if (!command.CanExecute(parameter))
            return false;

        command.Execute(parameter);
        return true;
    }
}

/// <summary>
/// Binds a single-step keyboard shortcut or two-step <see cref="MacKeyChord"/> to an <see cref="ICommand"/>.
/// </summary>
public sealed class MacKeyBinding : MacInputBinding
{
    private MacKeyChord _chord;

    /// <summary>
    /// Initializes a single-step key binding for <paramref name="gesture"/>.
    /// </summary>
    /// <param name="gesture">The keyboard gesture that triggers this binding. Must specify a valid <see cref="MacKey"/>.</param>
    /// <param name="command">Optional <see cref="ICommand"/> invoked when the gesture matches.</param>
    /// <param name="parameter">Optional parameter passed to <paramref name="command"/>.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="gesture"/> is empty.</exception>
    public MacKeyBinding(MacKeyGesture gesture, ICommand? command = null, object? parameter = null)
        : this(new MacKeyChord(gesture), command, parameter)
    {
    }

    /// <summary>
    /// Initializes a key binding for a single-step or two-step <paramref name="chord"/>.
    /// </summary>
    /// <param name="chord">The single-step shortcut or two-step chord that triggers this binding.</param>
    /// <param name="command">Optional <see cref="ICommand"/> invoked when the chord matches.</param>
    /// <param name="parameter">Optional parameter passed to <paramref name="command"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="chord"/> is <see langword="null"/>.</exception>
    public MacKeyBinding(MacKeyChord chord, ICommand? command = null, object? parameter = null)
        : base(command, parameter)
    {
        _chord = chord ?? throw new ArgumentNullException(nameof(chord));
    }

    /// <summary>
    /// Gets or sets the keyboard shortcut or two-step chord that triggers this binding.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when assigned a <see langword="null"/> value.</exception>
    public MacKeyChord Chord
    {
        get => _chord;
        set => _chord = value ?? throw new ArgumentNullException(nameof(value));
    }
}

/// <summary>
/// Binds a mouse button, modifier combination, and click count to an <see cref="ICommand"/>.
/// </summary>
public sealed class MacMouseBinding : MacInputBinding
{
    private int _clickCount = 1;

    /// <summary>
    /// Initializes a new instance of <see cref="MacMouseBinding"/>.
    /// </summary>
    public MacMouseBinding()
    {
    }

    /// <summary>
    /// Initializes a new mouse binding matching <paramref name="button"/>, <paramref name="modifiers"/>,
    /// and <paramref name="clickCount"/>.
    /// </summary>
    /// <param name="button">The pointer button required to trigger this binding.</param>
    /// <param name="modifiers">The keyboard modifiers required while pressing <paramref name="button"/>.</param>
    /// <param name="clickCount">The required click count (values less than <c>1</c> are clamped to <c>1</c>).</param>
    /// <param name="command">Optional <see cref="ICommand"/> invoked when the mouse input matches.</param>
    /// <param name="parameter">Optional parameter passed to <paramref name="command"/>.</param>
    public MacMouseBinding(
        MacPointerButton button,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        int clickCount = 1,
        ICommand? command = null,
        object? parameter = null)
        : base(command, parameter)
    {
        Button = button;
        Modifiers = modifiers;
        ClickCount = clickCount;
    }

    /// <summary>
    /// Gets or sets the pointer button required to trigger this binding.
    /// </summary>
    public MacPointerButton Button { get; set; }

    /// <summary>
    /// Gets or sets the keyboard modifiers required while pressing <see cref="Button"/>.
    /// </summary>
    public MacKeyModifiers Modifiers { get; set; }

    /// <summary>
    /// Gets or sets the required click count (for example <c>1</c> for single click or <c>2</c> for double click).
    /// Defaults to <c>1</c>.
    /// </summary>
    public int ClickCount
    {
        get => _clickCount;
        set => _clickCount = value < 1 ? 1 : value;
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="args"/> matches this binding's
    /// <see cref="Button"/>, <see cref="Modifiers"/>, and <see cref="ClickCount"/>.
    /// </summary>
    /// <param name="args">The pointer event arguments to evaluate.</param>
    /// <returns><see langword="true"/> if <paramref name="args"/> is non-null and matches this binding's button, modifiers, and click count; otherwise, <see langword="false"/>.</returns>
    public bool Matches(MacPointerEventArgs args)
    {
        if (args == null)
            return false;
        if (Button == MacPointerButton.None || args.Button != Button)
            return false;
        if (args.Modifiers != Modifiers)
            return false;

        return args.ClickCount == _clickCount;
    }
}

/// <summary>
/// Stateful input router supporting single-step key bindings, two-step keyboard chords (such as <c>Ctrl+K, Ctrl+C</c>)
/// with configurable expiration timeouts, Escape cancellation, and mouse command bindings.
/// </summary>
public sealed class MacChordGestureRouter
{
    private double _chordTimeoutSeconds = 1.5;
    private double _pendingTimestamp;

    /// <summary>
    /// Gets or sets the maximum elapsed time, in seconds, allowed between the first and second steps
    /// of a two-step keyboard chord before the pending prefix expires. Defaults to <c>1.5</c>.
    /// </summary>
    public double ChordTimeoutSeconds
    {
        get => _chordTimeoutSeconds;
        set => _chordTimeoutSeconds = double.IsNaN(value) || double.IsInfinity(value) || value < 0d ? 0d : value;
    }

    /// <summary>
    /// Gets the currently armed first-step chord gesture, or <see langword="null"/> when no chord is pending.
    /// </summary>
    public MacKeyGesture? PendingPrefix { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the router is currently awaiting the second gesture of a two-step chord.
    /// </summary>
    public bool HasPendingChord => PendingPrefix != null;

    /// <summary>
    /// Raised whenever <see cref="PendingPrefix"/> transitions (armed, completed, timed out, cancelled, or reset).
    /// </summary>
    public event Action<MacKeyGesture?>? PendingPrefixChanged;

    /// <summary>
    /// Clears any pending two-step chord prefix and resets the chord timeout state.
    /// </summary>
    public void Reset()
    {
        SetPendingPrefix(null, 0d);
    }

    /// <summary>
    /// Processes a key-down event against <paramref name="bindings"/>, handling pending chord expiration,
    /// two-step chord completion/cancellation, prefix arming (prioritized over single-step bindings),
    /// and single-step key binding execution.
    /// </summary>
    /// <param name="args">The key-down event arguments to inspect and mark as handled when consumed.</param>
    /// <param name="bindings">The sequence of input bindings to match against.</param>
    /// <param name="nowSeconds">Optional monotonic timestamp in seconds used for deterministic chord timeout evaluation. When <see langword="null"/>, uses the high-resolution system clock.</param>
    /// <returns><see langword="true"/> if the key event armed a chord prefix, canceled a pending chord, or executed a matching binding; otherwise, <see langword="false"/>.</returns>
    public bool ProcessKeyDown(
        MacKeyEventArgs args,
        IEnumerable<MacInputBinding> bindings,
        double? nowSeconds = null)
    {
        if (args == null || args.Handled || args.Key == MacKey.Unknown)
            return false;

        double now = nowSeconds.HasValue && !double.IsNaN(nowSeconds.Value) && !double.IsInfinity(nowSeconds.Value)
            ? nowSeconds.Value
            : GetCurrentTimestampSeconds();

        if (PendingPrefix.HasValue && (now - _pendingTimestamp) > _chordTimeoutSeconds)
            SetPendingPrefix(null, 0d);

        MacKeyGesture incoming = new(args.Key, args.Modifiers);

        if (PendingPrefix.HasValue)
        {
            MacKeyGesture pending = PendingPrefix.Value;
            SetPendingPrefix(null, 0d);

            if (bindings != null)
            {
                foreach (MacInputBinding binding in bindings)
                {
                    if (binding is not MacKeyBinding keyBinding || !keyBinding.IsEnabled)
                        continue;

                    MacKeyChord chord = keyBinding.Chord;
                    if (!chord.Second.HasValue || chord.First != pending || chord.Second.Value != incoming)
                        continue;

                    if (keyBinding.TryExecute())
                    {
                        args.Handled = true;
                        return true;
                    }
                }
            }

            if (args.Key == MacKey.Escape && args.Modifiers == MacKeyModifiers.None)
            {
                args.Handled = true;
                return true;
            }

            return false;
        }

        if (bindings == null)
            return false;

        MacKeyBinding? firstSingleStep = null;
        List<MacKeyBinding>? extraSingleSteps = null;

        foreach (MacInputBinding binding in bindings)
        {
            if (binding is not MacKeyBinding keyBinding || !keyBinding.IsEnabled)
                continue;

            MacKeyChord chord = keyBinding.Chord;
            if (chord.First != incoming)
                continue;

            if (chord.IsTwoStep)
            {
                SetPendingPrefix(incoming, now);
                args.Handled = true;
                return true;
            }

            if (firstSingleStep == null)
            {
                firstSingleStep = keyBinding;
            }
            else
            {
                extraSingleSteps ??= new List<MacKeyBinding>(2);
                extraSingleSteps.Add(keyBinding);
            }
        }

        if (firstSingleStep != null && firstSingleStep.TryExecute())
        {
            args.Handled = true;
            return true;
        }

        if (extraSingleSteps != null)
        {
            for (int i = 0; i < extraSingleSteps.Count; i++)
            {
                if (extraSingleSteps[i].TryExecute())
                {
                    args.Handled = true;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Processes a pointer-down event against <paramref name="bindings"/>, executing the first matching
    /// enabled <see cref="MacMouseBinding"/> whose command can execute.
    /// </summary>
    /// <param name="args">The pointer-down event arguments to inspect and mark as handled when consumed.</param>
    /// <param name="bindings">The sequence of input bindings to match against.</param>
    /// <returns><see langword="true"/> if a matching mouse binding executed its command; otherwise, <see langword="false"/>.</returns>
    public bool ProcessMouseDown(MacPointerEventArgs args, IEnumerable<MacInputBinding> bindings)
    {
        if (args == null || args.Handled || bindings == null)
            return false;

        foreach (MacInputBinding binding in bindings)
        {
            if (binding is not MacMouseBinding mouseBinding || !mouseBinding.IsEnabled)
                continue;

            if (!mouseBinding.Matches(args))
                continue;

            if (mouseBinding.TryExecute())
            {
                args.Handled = true;
                return true;
            }
        }

        return false;
    }

    private void SetPendingPrefix(MacKeyGesture? prefix, double timestamp)
    {
        bool changed = PendingPrefix != prefix;
        PendingPrefix = prefix;
        _pendingTimestamp = prefix.HasValue ? timestamp : 0d;

        if (changed)
            PendingPrefixChanged?.Invoke(prefix);
    }

    private static double GetCurrentTimestampSeconds() =>
        (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
}

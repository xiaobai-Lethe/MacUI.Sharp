using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Headless;

/// <summary>
/// Fluent headless UI testing session that hosts a <see cref="MacWindowRoot"/> without creating
/// any OS window, providing deterministic layout, pointer/keyboard/text/IME input simulation,
/// in-memory clipboard control, virtual animation clock stepping, <see cref="RecordingCanvas"/>
/// verification, and offscreen Skia PNG snapshot rendering.
/// </summary>
public sealed class MacTestSession : IDisposable
{
    private readonly bool _ownsRoot;
    private readonly bool _replacedClipboard;
    private IMacClipboard? _previousClipboard;
    private bool _hasLaidOut;
    private int _disposedFlag;

    private MacTestSession(MacWindowRoot root, bool ownsRoot, float width, float height, float dpiScale)
    {
        Root = root;
        _ownsRoot = ownsRoot;

        if (root.Clipboard is InMemoryClipboard existingClipboard)
        {
            Clipboard = existingClipboard;
        }
        else
        {
            _previousClipboard = root.Clipboard;
            _replacedClipboard = true;
            Clipboard = new InMemoryClipboard();
            root.Clipboard = Clipboard;
        }

        ViewportSize = new MacSize(width, height);
        DpiScale = dpiScale;
        LastPointerPosition = MacPoint.Zero;

        try
        {
            Layout();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>
    /// Creates a new headless test session wrapping <paramref name="content"/> inside a fresh
    /// <see cref="MacWindowRoot"/> and performs an initial layout pass.
    /// </summary>
    /// <param name="content">Root content element hosted inside the test window.</param>
    /// <param name="width">Initial logical viewport width in DIPs (must be finite and positive).</param>
    /// <param name="height">Initial logical viewport height in DIPs (must be finite and positive).</param>
    /// <param name="dpiScale">Initial DPI scale factor (must be finite and positive).</param>
    /// <param name="theme">Optional initial theme; defaults to <see cref="MacTheme.Light"/> when <see langword="null"/>.</param>
    /// <returns>A ready-to-use <see cref="MacTestSession"/> instance.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="width"/>, <paramref name="height"/>, or <paramref name="dpiScale"/> is not finite and positive.</exception>
    public static MacTestSession Create(
        MacElement content,
        float width = 960f,
        float height = 640f,
        float dpiScale = 1f,
        MacTheme? theme = null)
    {
        if (content is null)
            throw new ArgumentNullException(nameof(content));

        ValidatePositiveFinite(width, nameof(width), "Viewport width must be a finite positive value.");
        ValidatePositiveFinite(height, nameof(height), "Viewport height must be a finite positive value.");
        ValidatePositiveFinite(dpiScale, nameof(dpiScale), "DPI scale must be a finite positive value.");

        var root = new MacWindowRoot(theme)
        {
            Content = content
        };

        return new MacTestSession(root, ownsRoot: true, width, height, dpiScale);
    }

    /// <summary>
    /// Creates a headless test session around an existing <see cref="MacWindowRoot"/> and performs
    /// an initial layout pass at the specified viewport dimensions.
    /// </summary>
    /// <param name="root">Existing window root to drive in headless tests.</param>
    /// <param name="width">Initial logical viewport width in DIPs (must be finite and positive).</param>
    /// <param name="height">Initial logical viewport height in DIPs (must be finite and positive).</param>
    /// <param name="dpiScale">Initial DPI scale factor (must be finite and positive).</param>
    /// <returns>A ready-to-use <see cref="MacTestSession"/> wrapping <paramref name="root"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="width"/>, <paramref name="height"/>, or <paramref name="dpiScale"/> is not finite and positive.</exception>
    public static MacTestSession FromWindow(
        MacWindowRoot root,
        float width = 960f,
        float height = 640f,
        float dpiScale = 1f)
    {
        if (root is null)
            throw new ArgumentNullException(nameof(root));

        ValidatePositiveFinite(width, nameof(width), "Viewport width must be a finite positive value.");
        ValidatePositiveFinite(height, nameof(height), "Viewport height must be a finite positive value.");
        ValidatePositiveFinite(dpiScale, nameof(dpiScale), "DPI scale must be a finite positive value.");

        return new MacTestSession(root, ownsRoot: false, width, height, dpiScale);
    }

    /// <summary>
    /// Gets the hosted <see cref="MacWindowRoot"/> for this test session.
    /// </summary>
    public MacWindowRoot Root { get; }

    /// <summary>
    /// Gets the deterministic <see cref="InMemoryClipboard"/> bound to <see cref="Root"/>.
    /// </summary>
    public InMemoryClipboard Clipboard { get; }

    /// <summary>
    /// Gets the current logical viewport size in DIPs.
    /// </summary>
    public MacSize ViewportSize { get; private set; }

    /// <summary>
    /// Gets the current DPI scale factor used for offscreen Skia snapshot rendering.
    /// </summary>
    public float DpiScale { get; private set; }

    /// <summary>
    /// Gets the cumulative simulated virtual clock time in seconds advanced via
    /// <see cref="StepTime(double, int)"/> and <see cref="PumpUntilIdle(double, double)"/>.
    /// </summary>
    public double VirtualClockSeconds { get; private set; }

    /// <summary>
    /// Gets the total number of frames successfully rendered by <see cref="RenderToRecordingCanvas"/>
    /// and <see cref="RenderToPngBytes"/> during this session.
    /// </summary>
    public int RenderedFrameCount { get; private set; }

    /// <summary>
    /// Gets the element that currently holds keyboard focus in <see cref="Root"/>, or <see langword="null"/>.
    /// </summary>
    public MacElement? FocusedElement => Root.FocusManager.FocusedElement;

    /// <summary>
    /// Gets the most recent pointer coordinates dispatched through this session in window DIP coordinates.
    /// </summary>
    public MacPoint LastPointerPosition { get; private set; }

    /// <summary>
    /// Measures and arranges <see cref="Root"/> to <see cref="ViewportSize"/>.
    /// </summary>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    public MacTestSession Layout()
    {
        ThrowIfDisposed();

        Root.Measure(ViewportSize);
        Root.Arrange(new MacRect(0f, 0f, ViewportSize.Width, ViewportSize.Height));
        _hasLaidOut = true;
        return this;
    }

    /// <summary>
    /// Resizes the logical test viewport to <paramref name="width"/> by <paramref name="height"/> DIPs
    /// and runs a fresh layout pass.
    /// </summary>
    /// <param name="width">New logical viewport width in DIPs (must be finite and positive).</param>
    /// <param name="height">New logical viewport height in DIPs (must be finite and positive).</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="width"/> or <paramref name="height"/> is not finite and positive.</exception>
    public MacTestSession Resize(float width, float height)
    {
        ThrowIfDisposed();

        ValidatePositiveFinite(width, nameof(width), "Viewport width must be a finite positive value.");
        ValidatePositiveFinite(height, nameof(height), "Viewport height must be a finite positive value.");

        var nextSize = new MacSize(width, height);
        if (ViewportSize != nextSize)
        {
            ViewportSize = nextSize;
            Root.InvalidateMeasure();
        }

        return Layout();
    }

    /// <summary>
    /// Updates <see cref="DpiScale"/> for subsequent offscreen snapshot renders and invalidates layout/visuals
    /// when the scale changes.
    /// </summary>
    /// <param name="dpiScale">New DPI scale factor (must be finite and positive).</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="dpiScale"/> is not finite and positive.</exception>
    public MacTestSession SetDpiScale(float dpiScale)
    {
        ThrowIfDisposed();
        ValidatePositiveFinite(dpiScale, nameof(dpiScale), "DPI scale must be a finite positive value.");

        if (Math.Abs(DpiScale - dpiScale) > 0.0001f)
        {
            DpiScale = dpiScale;
            Root.InvalidateMeasure();
            Root.InvalidateVisual(null);
        }

        return this;
    }

    /// <summary>
    /// Simulates window activation or deactivation on <see cref="Root"/>.
    /// </summary>
    /// <param name="isActive"><see langword="true"/> to activate the window; <see langword="false"/> to deactivate it.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    public MacTestSession SetWindowActive(bool isActive)
    {
        ThrowIfDisposed();
        Root.DispatchWindowActivation(isActive);
        return this;
    }

    /// <summary>
    /// Computes the center point of <paramref name="element"/> in window DIP coordinates via
    /// <see cref="MacElement.PointToWindow(MacPoint)"/>, ensuring layout is up to date first.
    /// </summary>
    /// <param name="element">Target element in the visual tree.</param>
    /// <returns>The element's transformed center point in window DIP coordinates.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="element"/> is <see langword="null"/>.</exception>
    public MacPoint GetElementCenter(MacElement element)
    {
        ThrowIfDisposed();
        if (element is null)
            throw new ArgumentNullException(nameof(element));

        EnsureLayoutUpToDate();
        return element.PointToWindow(element.Bounds.Center);
    }

    /// <summary>
    /// Moves the simulated pointer to <paramref name="windowPoint"/> in window DIP coordinates.
    /// </summary>
    /// <param name="windowPoint">Destination point in window DIP coordinates.</param>
    /// <param name="modifiers">Active keyboard modifier keys.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    public MacTestSession MoveTo(MacPoint windowPoint, MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        ThrowIfDisposed();
        EnsureLayoutUpToDate();

        LastPointerPosition = windowPoint;
        Root.DispatchPointerMove(windowPoint, modifiers);
        return this;
    }

    /// <summary>
    /// Moves the simulated pointer to the center of <paramref name="element"/>.
    /// </summary>
    /// <param name="element">Target element to hover.</param>
    /// <param name="modifiers">Active keyboard modifier keys.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="element"/> is <see langword="null"/>.</exception>
    public MacTestSession MoveTo(MacElement element, MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        return MoveTo(GetElementCenter(element), modifiers);
    }

    /// <summary>
    /// Simulates a pointer click (move, button press, and button release) at <paramref name="windowPoint"/>.
    /// </summary>
    /// <param name="windowPoint">Target point in window DIP coordinates.</param>
    /// <param name="button">Mouse button to press and release.</param>
    /// <param name="modifiers">Active keyboard modifier keys.</param>
    /// <param name="clickCount">Click count reported on press (must be at least 1).</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="clickCount"/> is less than <c>1</c>.</exception>
    public MacTestSession Click(
        MacPoint windowPoint,
        MacPointerButton button = MacPointerButton.Left,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        int clickCount = 1)
    {
        ThrowIfDisposed();
        if (clickCount < 1)
            throw new ArgumentOutOfRangeException(nameof(clickCount), clickCount, "Click count must be at least 1.");

        EnsureLayoutUpToDate();
        LastPointerPosition = windowPoint;
        Root.DispatchPointerMove(windowPoint, modifiers);
        Root.DispatchPointerDown(windowPoint, button, modifiers, clickCount);
        Root.DispatchPointerUp(windowPoint, button, modifiers);
        return this;
    }

    /// <summary>
    /// Simulates a pointer click (move, button press, and button release) at the center of <paramref name="element"/>.
    /// </summary>
    /// <param name="element">Target element to click.</param>
    /// <param name="button">Mouse button to press and release.</param>
    /// <param name="modifiers">Active keyboard modifier keys.</param>
    /// <param name="clickCount">Click count reported on press (must be at least 1).</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="element"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="clickCount"/> is less than <c>1</c>.</exception>
    public MacTestSession Click(
        MacElement element,
        MacPointerButton button = MacPointerButton.Left,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        int clickCount = 1)
    {
        return Click(GetElementCenter(element), button, modifiers, clickCount);
    }

    /// <summary>
    /// Simulates a left-button double click (first click with <c>clickCount = 1</c> followed by
    /// second click with <c>clickCount = 2</c>) at <paramref name="windowPoint"/>.
    /// </summary>
    /// <param name="windowPoint">Target point in window DIP coordinates.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    public MacTestSession DoubleClick(MacPoint windowPoint)
    {
        ThrowIfDisposed();
        EnsureLayoutUpToDate();

        LastPointerPosition = windowPoint;
        Root.DispatchPointerMove(windowPoint, MacKeyModifiers.None);
        Root.DispatchPointerDown(windowPoint, MacPointerButton.Left, MacKeyModifiers.None, 1);
        Root.DispatchPointerUp(windowPoint, MacPointerButton.Left, MacKeyModifiers.None);
        Root.DispatchPointerDown(windowPoint, MacPointerButton.Left, MacKeyModifiers.None, 2);
        Root.DispatchPointerUp(windowPoint, MacPointerButton.Left, MacKeyModifiers.None);
        return this;
    }

    /// <summary>
    /// Simulates a left-button double click at the center of <paramref name="element"/>.
    /// </summary>
    /// <param name="element">Target element to double click.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="element"/> is <see langword="null"/>.</exception>
    public MacTestSession DoubleClick(MacElement element)
    {
        return DoubleClick(GetElementCenter(element));
    }

    /// <summary>
    /// Simulates a right-button click at <paramref name="windowPoint"/>.
    /// </summary>
    /// <param name="windowPoint">Target point in window DIP coordinates.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    public MacTestSession RightClick(MacPoint windowPoint)
    {
        return Click(windowPoint, MacPointerButton.Right, MacKeyModifiers.None, clickCount: 1);
    }

    /// <summary>
    /// Simulates a right-button click at the center of <paramref name="element"/>.
    /// </summary>
    /// <param name="element">Target element to right-click.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="element"/> is <see langword="null"/>.</exception>
    public MacTestSession RightClick(MacElement element)
    {
        return Click(GetElementCenter(element), MacPointerButton.Right, MacKeyModifiers.None, clickCount: 1);
    }

    /// <summary>
    /// Simulates a pointer drag gesture from <paramref name="from"/> to <paramref name="to"/> across
    /// <paramref name="steps"/> linear interpolation steps.
    /// </summary>
    /// <param name="from">Drag start point in window DIP coordinates.</param>
    /// <param name="to">Drag end point in window DIP coordinates.</param>
    /// <param name="steps">Number of intermediate pointer move steps (must be at least 1).</param>
    /// <param name="button">Mouse button held during the drag.</param>
    /// <param name="modifiers">Active keyboard modifier keys.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="steps"/> is less than <c>1</c>.</exception>
    public MacTestSession Drag(
        MacPoint from,
        MacPoint to,
        int steps = 8,
        MacPointerButton button = MacPointerButton.Left,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        ThrowIfDisposed();
        if (steps < 1)
            throw new ArgumentOutOfRangeException(nameof(steps), steps, "Drag step count must be at least 1.");

        EnsureLayoutUpToDate();

        LastPointerPosition = from;
        Root.DispatchPointerMove(from, modifiers);
        Root.DispatchPointerDown(from, button, modifiers, 1);

        for (int i = 1; i <= steps; i++)
        {
            MacPoint current = i == steps
                ? to
                : new MacPoint(
                    from.X + (to.X - from.X) * (i / (float)steps),
                    from.Y + (to.Y - from.Y) * (i / (float)steps));

            LastPointerPosition = current;
            Root.DispatchPointerMove(current, modifiers);
        }

        LastPointerPosition = to;
        Root.DispatchPointerUp(to, button, modifiers);
        return this;
    }

    /// <summary>
    /// Simulates a pointer drag gesture from the center of <paramref name="from"/> to the center of
    /// <paramref name="to"/> across <paramref name="steps"/> linear interpolation steps.
    /// </summary>
    /// <param name="from">Source element where the drag begins.</param>
    /// <param name="to">Destination element where the drag ends.</param>
    /// <param name="steps">Number of intermediate pointer move steps (must be at least 1).</param>
    /// <param name="button">Mouse button held during the drag.</param>
    /// <param name="modifiers">Active keyboard modifier keys.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="from"/> or <paramref name="to"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="steps"/> is less than <c>1</c>.</exception>
    public MacTestSession Drag(
        MacElement from,
        MacElement to,
        int steps = 8,
        MacPointerButton button = MacPointerButton.Left,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        ThrowIfDisposed();
        if (from is null)
            throw new ArgumentNullException(nameof(from));
        if (to is null)
            throw new ArgumentNullException(nameof(to));

        MacPoint startPoint = GetElementCenter(from);
        MacPoint endPoint = GetElementCenter(to);
        return Drag(startPoint, endPoint, steps, button, modifiers);
    }

    /// <summary>
    /// Simulates a mouse wheel or trackpad scroll event at <paramref name="windowPoint"/>.
    /// </summary>
    /// <param name="windowPoint">Pointer position in window DIP coordinates.</param>
    /// <param name="deltaX">Horizontal scroll delta.</param>
    /// <param name="deltaY">Vertical scroll delta.</param>
    /// <param name="modifiers">Active keyboard modifier keys.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    public MacTestSession ScrollWheel(
        MacPoint windowPoint,
        float deltaX,
        float deltaY,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        ThrowIfDisposed();
        EnsureLayoutUpToDate();

        LastPointerPosition = windowPoint;
        Root.DispatchPointerWheel(windowPoint, deltaX, deltaY, modifiers);
        return this;
    }

    /// <summary>
    /// Simulates a mouse wheel or trackpad scroll event at the center of <paramref name="element"/>.
    /// </summary>
    /// <param name="element">Target element under the scroll wheel.</param>
    /// <param name="deltaX">Horizontal scroll delta.</param>
    /// <param name="deltaY">Vertical scroll delta.</param>
    /// <param name="modifiers">Active keyboard modifier keys.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="element"/> is <see langword="null"/>.</exception>
    public MacTestSession ScrollWheel(
        MacElement element,
        float deltaX,
        float deltaY,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        return ScrollWheel(GetElementCenter(element), deltaX, deltaY, modifiers);
    }

    /// <summary>
    /// Dispatches a key-down event to <see cref="Root"/>.
    /// </summary>
    /// <param name="key">Key pressed.</param>
    /// <param name="modifiers">Active keyboard modifier keys.</param>
    /// <param name="isRepeat"><see langword="true"/> if this is an auto-repeat keystroke.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    public MacTestSession KeyDown(MacKey key, MacKeyModifiers modifiers = MacKeyModifiers.None, bool isRepeat = false)
    {
        ThrowIfDisposed();
        Root.DispatchKeyDown(key, modifiers, isRepeat);
        return this;
    }

    /// <summary>
    /// Dispatches a key-up event to <see cref="Root"/>.
    /// </summary>
    /// <param name="key">Key released.</param>
    /// <param name="modifiers">Active keyboard modifier keys.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    public MacTestSession KeyUp(MacKey key, MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        ThrowIfDisposed();
        Root.DispatchKeyUp(key, modifiers);
        return this;
    }

    /// <summary>
    /// Dispatches a complete key press (key-down followed by key-up) to <see cref="Root"/>.
    /// </summary>
    /// <param name="key">Key pressed and released.</param>
    /// <param name="modifiers">Active keyboard modifier keys.</param>
    /// <param name="isRepeat"><see langword="true"/> if the key-down event represents an auto-repeat keystroke.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    public MacTestSession PressKey(MacKey key, MacKeyModifiers modifiers = MacKeyModifiers.None, bool isRepeat = false)
    {
        ThrowIfDisposed();
        Root.DispatchKeyDown(key, modifiers, isRepeat);
        Root.DispatchKeyUp(key, modifiers);
        return this;
    }

    /// <summary>
    /// Types <paramref name="text"/> into the currently focused element, routing <c>\r\n</c>, <c>\n</c>,
    /// and <c>\r</c> as <see cref="MacKey.Enter"/> key presses, <c>\t</c> as <see cref="MacKey.Tab"/> key
    /// presses, and contiguous text chunks as text input events.
    /// </summary>
    /// <param name="text">Text sequence to type.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
    public MacTestSession TypeText(string text)
    {
        ThrowIfDisposed();
        if (text is null)
            throw new ArgumentNullException(nameof(text));

        if (text.Length == 0)
            return this;

        int chunkStart = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch == '\r' || ch == '\n' || ch == '\t')
            {
                if (i > chunkStart)
                {
                    Root.DispatchTextInput(text.Substring(chunkStart, i - chunkStart));
                }

                if (ch == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    PressKey(MacKey.Enter);
                }
                else if (ch == '\n')
                {
                    PressKey(MacKey.Enter);
                }
                else
                {
                    PressKey(MacKey.Tab);
                }

                chunkStart = i + 1;
            }
        }

        if (chunkStart < text.Length)
        {
            string tail = chunkStart == 0 ? text : text.Substring(chunkStart);
            Root.DispatchTextInput(tail);
        }

        return this;
    }

    /// <summary>
    /// Dispatches an IME (CJK) pre-edit or committed composition event to the currently focused element.
    /// </summary>
    /// <param name="preedit">Composition string (or committed text when <paramref name="isCommitted"/> is <see langword="true"/>).</param>
    /// <param name="cursorIndex">Caret index within <paramref name="preedit"/>.</param>
    /// <param name="isActive">Whether an IME composition session is currently active.</param>
    /// <param name="isCommitted">Whether <paramref name="preedit"/> is finalized and committed.</param>
    /// <param name="clauses">Optional per-clause IME attribute spans.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    public MacTestSession SendImeComposition(
        string preedit,
        int cursorIndex,
        bool isActive = true,
        bool isCommitted = false,
        IReadOnlyList<MacImeClauseSpan>? clauses = null)
    {
        ThrowIfDisposed();

        var args = new MacImeCompositionEventArgs(
            preedit ?? string.Empty,
            cursorIndex,
            isActive,
            isCommitted)
        {
            Clauses = clauses ?? Array.Empty<MacImeClauseSpan>()
        };

        Root.DispatchImeComposition(args);
        return this;
    }

    /// <summary>
    /// Sets the text contents of <see cref="Clipboard"/>, or clears the clipboard when <paramref name="text"/> is <see langword="null"/>.
    /// </summary>
    /// <param name="text">Text to place on the clipboard, or <see langword="null"/> to clear it.</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    public MacTestSession SetClipboardText(string? text)
    {
        ThrowIfDisposed();

        if (text is null)
            Clipboard.Clear();
        else
            Clipboard.SetText(text);

        return this;
    }

    /// <summary>
    /// Reads the current text contents of <see cref="Clipboard"/>, or <see langword="null"/> if empty.
    /// </summary>
    /// <returns>The current clipboard text, or <see langword="null"/>.</returns>
    public string? GetClipboardText()
    {
        return Clipboard.GetText();
    }

    /// <summary>
    /// Deterministically advances <see cref="VirtualClockSeconds"/> by <paramref name="totalSeconds"/>
    /// across <paramref name="steps"/> equal increments, stepping animations via
    /// <see cref="MacWindowRoot.StepAnimations(double)"/> on each step.
    /// </summary>
    /// <param name="totalSeconds">Total simulated time in seconds (must be finite and non-negative).</param>
    /// <param name="steps">Number of animation increments to execute (must be at least 1).</param>
    /// <returns>This <see cref="MacTestSession"/> for fluent chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="totalSeconds"/> is not finite and non-negative or <paramref name="steps"/> is less than <c>1</c>.</exception>
    public MacTestSession StepTime(double totalSeconds, int steps = 1)
    {
        ThrowIfDisposed();

        if (double.IsNaN(totalSeconds) || double.IsInfinity(totalSeconds) || totalSeconds < 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(totalSeconds),
                totalSeconds,
                "Total step duration must be a finite non-negative number of seconds.");
        }

        if (steps < 1)
            throw new ArgumentOutOfRangeException(nameof(steps), steps, "Step count must be at least 1.");

        if (totalSeconds == 0.0)
            return this;

        double startClock = VirtualClockSeconds;
        double dt = totalSeconds / steps;

        for (int i = 0; i < steps; i++)
        {
            VirtualClockSeconds = i == steps - 1
                ? startClock + totalSeconds
                : startClock + (dt * (i + 1));
            Root.StepAnimations(dt);
        }

        return this;
    }

    /// <summary>
    /// Advances the virtual clock in fixed <paramref name="stepSeconds"/> increments while animations remain
    /// active in <see cref="Root"/> (including <see cref="MacWindowRoot.HasActiveAnimation"/>,
    /// <see cref="MacWindowRoot.AnimationClock"/>, and active visual tree element animations), stopping once
    /// idle or when <paramref name="maxSeconds"/> has elapsed.
    /// </summary>
    /// <param name="maxSeconds">Maximum simulated duration in seconds (must be finite and non-negative).</param>
    /// <param name="stepSeconds">Per-step increment in seconds (must be finite and positive; defaults to 60 FPS).</param>
    /// <returns>The number of animation steps executed.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxSeconds"/> is not finite and non-negative or <paramref name="stepSeconds"/> is not finite and positive.</exception>
    public int PumpUntilIdle(double maxSeconds = 2.0, double stepSeconds = 1.0 / 60.0)
    {
        ThrowIfDisposed();

        if (double.IsNaN(maxSeconds) || double.IsInfinity(maxSeconds) || maxSeconds < 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxSeconds),
                maxSeconds,
                "Maximum pump duration must be a finite non-negative number of seconds.");
        }

        if (double.IsNaN(stepSeconds) || double.IsInfinity(stepSeconds) || stepSeconds <= 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(stepSeconds),
                stepSeconds,
                "Step duration must be a finite positive number of seconds.");
        }

        if (maxSeconds == 0.0)
            return 0;

        int stepsTaken = 0;
        double elapsed = 0.0;
        double startClock = VirtualClockSeconds;

        while (elapsed < maxSeconds - 1e-9 && HasActiveAnimations())
        {
            double remaining = maxSeconds - elapsed;
            double dt = remaining < stepSeconds ? remaining : stepSeconds;
            double nextElapsed = elapsed + dt;
            if (nextElapsed <= elapsed)
                break;

            elapsed = nextElapsed > maxSeconds ? maxSeconds : nextElapsed;
            VirtualClockSeconds = startClock + elapsed;
            Root.StepAnimations(dt);
            stepsTaken++;
        }

        return stepsTaken;
    }

    /// <summary>
    /// Ensures layout is up to date, renders a full frame of <see cref="Root"/> onto a fresh
    /// <see cref="RecordingCanvas"/> via <see cref="MacWindowRoot.RenderToCanvas(IMacCanvas, MacSize)"/>,
    /// verifies that <see cref="RecordingCanvas.SaveDepth"/> is balanced (<c>0</c>), and increments
    /// <see cref="RenderedFrameCount"/>.
    /// </summary>
    /// <returns>The populated <see cref="RecordingCanvas"/> for the rendered frame.</returns>
    /// <exception cref="InvalidOperationException">Thrown if the rendered frame leaves an unbalanced canvas save stack.</exception>
    public RecordingCanvas RenderToRecordingCanvas()
    {
        ThrowIfDisposed();
        EnsureLayoutUpToDate();

        var canvas = new RecordingCanvas();
        bool previousPartialRepaint = Root.EnablePartialRepaint;
        Root.EnablePartialRepaint = false;
        try
        {
            Root.RenderToCanvas(canvas, ViewportSize);
        }
        finally
        {
            Root.EnablePartialRepaint = previousPartialRepaint;
        }

        if (canvas.SaveDepth != 0)
        {
            throw new InvalidOperationException(
                $"Unbalanced canvas Save/Restore depth detected after rendering frame: expected SaveDepth == 0, actual SaveDepth == {canvas.SaveDepth}.");
        }

        RenderedFrameCount++;
        return canvas;
    }

    /// <summary>
    /// Ensures layout is up to date, renders a full offscreen Skia frame of <see cref="Root"/> at
    /// <see cref="ViewportSize"/> and <see cref="DpiScale"/> via
    /// <see cref="SkiaSnapshotExporter.RenderToPngBytes(MacSize, float, Action{IMacCanvas, MacSize})"/>,
    /// and increments <see cref="RenderedFrameCount"/>.
    /// </summary>
    /// <returns>Lossless PNG-encoded bytes for the rendered frame.</returns>
    public byte[] RenderToPngBytes()
    {
        ThrowIfDisposed();
        MacHeadlessExtensions.EnsureSkiaRegistered();
        EnsureLayoutUpToDate();

        bool previousPartialRepaint = Root.EnablePartialRepaint;
        Root.EnablePartialRepaint = false;
        try
        {
            byte[] pngBytes = SkiaSnapshotExporter.RenderToPngBytes(
                ViewportSize,
                DpiScale,
                (canvas, size) => Root.RenderToCanvas(canvas, size));
            RenderedFrameCount++;
            return pngBytes;
        }
        finally
        {
            Root.EnablePartialRepaint = previousPartialRepaint;
        }
    }

    /// <summary>
    /// Releases session clipboard, overlays, popups, DevTools, and root bindings gracefully.
    /// Safe to call multiple times.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            return;

        RestoreSessionClipboard();

        if (_ownsRoot)
        {
            ClearOwnedClipboard();
            CleanupDevToolsOverlay(detachFromRoot: true);
            ClearSavedFocusBeforeTeardown();
            CloseAllPopups();
            DismissOverlaysAndTransitions();
            CancelInputAndTransientServices();
            ClearOwnedAnimationsAndHotkeys();
            ClearFocusState();
            DetachOwnedWindowAndGlobalBindings();
            DetachOwnedVisualTreeChildren();
            DisposeOwnedRootIfDisposable();
        }
        else
        {
            CleanupDevToolsOverlay(detachFromRoot: false);
            CloseAllPopups();
            CancelInputAndTransientServices();
        }
    }

    private void RestoreSessionClipboard()
    {
        IMacClipboard? previousClipboard = Interlocked.Exchange(ref _previousClipboard, null);
        if (!_replacedClipboard)
            return;

        try
        {
            Root.Clipboard = previousClipboard ?? new InMemoryClipboard();
        }
        catch
        {
            // Best-effort clipboard restoration during deterministic teardown.
        }

        try
        {
            Clipboard.Clear();
        }
        catch
        {
            // Best-effort session clipboard cleanup.
        }
    }

    private void ClearOwnedClipboard()
    {
        try
        {
            Clipboard.Clear();
        }
        catch
        {
            // Best-effort clipboard cleanup during teardown.
        }
    }

    private void CleanupDevToolsOverlay(bool detachFromRoot)
    {
        MacDevToolsOverlay? devTools = Root.DevToolsOverlay;
        if (devTools is null)
            return;

        try
        {
            devTools.Close();
        }
        catch
        {
            // Isolate DevTools Close/OpenChanged subscriber exceptions during teardown.
        }

        try
        {
            devTools.SelectElement(null);
        }
        catch
        {
            // Isolate SelectedElementChanged subscriber exceptions during teardown.
        }

        if (!detachFromRoot)
            return;

        try
        {
            devTools.ShowLayoutBounds = false;
            devTools.ShowDirtyRectHeatmap = false;
            devTools.ShowPerformanceHud = false;
            devTools.Telemetry.ClearDirtyRects();
            devTools.Telemetry.ClearEvents();
            devTools.Telemetry.ClearFrameSamples();
        }
        catch
        {
            // Best-effort DevTools telemetry reset.
        }

        if ((object)devTools is IDisposable disposableDevTools)
        {
            try
            {
                disposableDevTools.Dispose();
            }
            catch
            {
                // Best-effort DevTools disposal.
            }
        }

        try
        {
            Root.DevToolsOverlay = null;
        }
        catch
        {
            // Best-effort DevTools detachment.
        }
    }

    private void ClearSavedFocusBeforeTeardown()
    {
        try
        {
            Root.FocusManager.ClearSavedFocus();
        }
        catch
        {
            // Best-effort focus restoration stack cleanup before closing modal popups/overlays.
        }
    }

    private void CloseAllPopups()
    {
        int stagnantPasses = 0;
        int maxPasses = Math.Min(64, Math.Max(4, Root.PopupLayer.Entries.Count + 2));

        for (int pass = 0; pass < maxPasses && Root.PopupLayer.HasOpenPopups; pass++)
        {
            int countBefore = Root.PopupLayer.Entries.Count;
            try
            {
                Root.PopupLayer.CloseAll();
            }
            catch
            {
                // Continue closing remaining popups even if a popup's OnClosed callback threw.
            }

            if (Root.PopupLayer.Entries.Count >= countBefore)
            {
                stagnantPasses++;
                if (stagnantPasses >= 2)
                    break;
            }
            else
            {
                stagnantPasses = 0;
            }
        }

        try
        {
            Root.PopupLayer.SnapAnimations();
        }
        catch
        {
            // Best-effort popup animation cleanup.
        }
    }

    private void DismissOverlaysAndTransitions()
    {
        try
        {
            Root.DismissOverlay();
        }
        catch
        {
            // Best-effort modal overlay dismissal.
        }

        try
        {
            Root.SnapTransitions();
        }
        catch
        {
            // Best-effort cancellation of exiting overlay and theme veil transitions.
        }
    }

    private void CancelInputAndTransientServices()
    {
        try
        {
            Root.PointerRouter.CancelCapture();
        }
        catch
        {
            // Best-effort pointer capture and hover chain reset.
        }

        try
        {
            Root.DragDropManager.CancelDrag();
        }
        catch
        {
            // Best-effort drag-and-drop session cancellation.
        }

        try
        {
            Root.TooltipService.Hide();
        }
        catch
        {
            // Best-effort hover tooltip dismissal.
        }
    }

    private void ClearOwnedAnimationsAndHotkeys()
    {
        try
        {
            Root.AnimationClock.Clear();
        }
        catch
        {
            // Best-effort animation clock cleanup.
        }

        try
        {
            Root.Hotkeys.Clear();
        }
        catch
        {
            // Best-effort hotkey registration cleanup.
        }
    }

    private void ClearFocusState()
    {
        try
        {
            Root.FocusManager.ClearSavedFocus();
            Root.FocusManager.ClearFocus();
            Root.FocusManager.ScrollElementIntoViewCallback = null;
        }
        catch
        {
            // Best-effort focus cleanup.
        }
    }

    private void DetachOwnedWindowAndGlobalBindings()
    {
        IPlatformWindow? attachedWindow = Root.AttachedWindow;

        try
        {
            IReadOnlyList<MacManagedWindow> managedWindows = MacWindowManager.Windows;
            for (int i = 0; i < managedWindows.Count; i++)
            {
                MacManagedWindow managed = managedWindows[i];
                if (ReferenceEquals(managed.Root, Root))
                {
                    try
                    {
                        managed.Dispose();
                    }
                    catch
                    {
                        // Best-effort managed window teardown.
                    }
                }
            }
        }
        catch
        {
            // Best-effort MacWindowManager cleanup.
        }

        if (attachedWindow is MacHeadlessWindow headlessWindow && ReferenceEquals(headlessWindow.Root, Root))
        {
            try
            {
                headlessWindow.AttachRoot(null);
            }
            catch
            {
                // Best-effort headless window root detachment.
            }
        }

        try
        {
            Root.PopupLayer.AttachOsPopupHost(null);
        }
        catch
        {
            // Best-effort OS popup host detachment.
        }

        try
        {
            Root.DetachPlatformWindow();
        }
        catch
        {
            // Best-effort platform window and visual tree detachment.
        }

        try
        {
            if (ReferenceEquals(MacUIContext.Root, Root))
            {
                MacUIContext.Clear();
            }
        }
        catch
        {
            // Best-effort global MacUIContext cleanup for this owned root.
        }
    }

    private void DetachOwnedVisualTreeChildren()
    {
        try
        {
            Root.Content = null;
        }
        catch
        {
            // Best-effort content detachment.
        }

        try
        {
            Root.Sidebar = null;
        }
        catch
        {
            // Best-effort sidebar detachment.
        }

        try
        {
            Root.FeedbackOverlay = null;
        }
        catch
        {
            // Best-effort feedback overlay detachment.
        }

        try
        {
            Root.TitleBar.LeadingContent = null;
            Root.TitleBar.TrailingContent = null;
        }
        catch
        {
            // Best-effort titlebar custom slot detachment.
        }

        try
        {
            IReadOnlyList<MacElement> remaining = Root.Children;
            List<MacElement>? extras = null;
            for (int i = 0; i < remaining.Count; i++)
            {
                MacElement child = remaining[i];
                if (!ReferenceEquals(child, Root.TitleBar) && !ReferenceEquals(child, Root.PopupLayer))
                {
                    extras ??= new List<MacElement>(4);
                    extras.Add(child);
                }
            }

            if (extras is not null)
            {
                for (int i = 0; i < extras.Count; i++)
                {
                    Root.RemoveChild(extras[i]);
                }
            }
        }
        catch
        {
            // Best-effort detachment of any extra custom root children.
        }
    }

    private void DisposeOwnedRootIfDisposable()
    {
        if (Root is IDisposable disposableRoot)
        {
            try
            {
                disposableRoot.Dispose();
            }
            catch
            {
                // Best-effort owned root disposal.
            }
        }
    }

    private void EnsureLayoutUpToDate()
    {
        if (!_hasLaidOut || Root.IsMeasureDirty || Root.IsArrangeDirty)
        {
            Root.Measure(ViewportSize);
            Root.Arrange(new MacRect(0f, 0f, ViewportSize.Width, ViewportSize.Height));
            _hasLaidOut = true;
        }
    }

    private bool HasActiveAnimations() =>
        Root.HasActiveAnimation ||
        Root.AnimationClock.HasActiveAnimations ||
        Root.GetNextAnimationWakeDelaySeconds().HasValue;

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _disposedFlag) != 0)
            throw new ObjectDisposedException(nameof(MacTestSession));
    }

    private static void ValidatePositiveFinite(float value, string paramName, string message)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            throw new ArgumentOutOfRangeException(paramName, value, message);
    }
}

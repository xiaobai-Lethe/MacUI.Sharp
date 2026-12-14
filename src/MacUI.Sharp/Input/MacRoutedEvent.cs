using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Input;

/// <summary>
/// Specifies how a <see cref="MacRoutedEvent"/> propagates through the visual tree.
/// </summary>
public enum MacRoutingStrategy
{
    /// <summary>
    /// Routes downward from the visual tree root to the originating source element (preview phase).
    /// </summary>
    Tunnel = 0,

    /// <summary>
    /// Routes upward from the originating source element toward the visual tree root.
    /// </summary>
    Bubble = 1,

    /// <summary>
    /// Invokes handlers only on the originating source element without traversing ancestors.
    /// </summary>
    Direct = 2
}

/// <summary>
/// Base event data payload for events dispatched through the unified MacUI.Sharp routed event system.
/// </summary>
public class MacRoutedEventArgs : EventArgs
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacRoutedEventArgs"/>.
    /// </summary>
    /// <param name="routedEvent">Optional routed event identifier associated with this payload.</param>
    /// <param name="source">Optional originating source object raising the event.</param>
    public MacRoutedEventArgs(MacRoutedEvent? routedEvent = null, object? source = null)
    {
        RoutedEvent = routedEvent;
        Source = source;
        OriginalSource = source;
        if (routedEvent != null)
            Route = routedEvent.RoutingStrategy;
    }

    /// <summary>
    /// Gets or sets the <see cref="MacRoutedEvent"/> identifier associated with this event invocation.
    /// </summary>
    public MacRoutedEvent? RoutedEvent { get; set; }

    /// <summary>
    /// Gets or sets the logical source element reporting the event.
    /// </summary>
    public object? Source { get; set; }

    /// <summary>
    /// Gets the innermost original element that initiated the event prior to routing.
    /// </summary>
    public object? OriginalSource { get; internal set; }

    /// <summary>
    /// Gets or sets a value indicating whether a handler has handled the event and should stop further propagation
    /// to subsequent handlers unless they opted into receiving handled events.
    /// </summary>
    public virtual bool Handled { get; set; }

    /// <summary>
    /// Gets the active <see cref="MacRoutingStrategy"/> phase currently executing for this event dispatch.
    /// </summary>
    public MacRoutingStrategy Route { get; internal set; }
}

/// <summary>
/// Routed event arguments carrying pointer input details from <see cref="MacPointerEventArgs"/>.
/// Synchronizes <see cref="Handled"/> directly with <see cref="PointerArgs"/>.
/// </summary>
public sealed class MacPointerRoutedEventArgs : MacRoutedEventArgs
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacPointerRoutedEventArgs"/> wrapping <paramref name="pointerArgs"/>.
    /// </summary>
    /// <param name="pointerArgs">Underlying pointer event payload.</param>
    /// <param name="routedEvent">Optional routed event identifier.</param>
    /// <param name="source">Optional originating source object.</param>
    public MacPointerRoutedEventArgs(
        MacPointerEventArgs pointerArgs,
        MacRoutedEvent? routedEvent = null,
        object? source = null)
        : base(routedEvent, source)
    {
        PointerArgs = pointerArgs ?? throw new ArgumentNullException(nameof(pointerArgs));
    }

    /// <summary>
    /// Initializes a new instance of <see cref="MacPointerRoutedEventArgs"/> with explicit routing metadata
    /// and underlying <paramref name="pointerArgs"/>.
    /// </summary>
    /// <param name="routedEvent">Optional routed event identifier.</param>
    /// <param name="source">Optional originating source object.</param>
    /// <param name="pointerArgs">Underlying pointer event payload.</param>
    public MacPointerRoutedEventArgs(
        MacRoutedEvent? routedEvent,
        object? source,
        MacPointerEventArgs pointerArgs)
        : this(pointerArgs, routedEvent, source)
    {
    }

    /// <summary>
    /// Gets the underlying pointer event payload.
    /// </summary>
    public MacPointerEventArgs PointerArgs { get; }

    /// <summary>
    /// Gets the pointer coordinates in device-independent pixels (DIP).
    /// </summary>
    public MacPoint Position => PointerArgs.Position;

    /// <summary>
    /// Gets the pointer button associated with this event.
    /// </summary>
    public MacPointerButton Button => PointerArgs.Button;

    /// <summary>
    /// Gets the keyboard modifier flags active when the pointer event occurred.
    /// </summary>
    public MacKeyModifiers Modifiers => PointerArgs.Modifiers;

    /// <summary>
    /// Gets the multi-click count (1 for single click, 2 for double click, etc.).
    /// </summary>
    public int ClickCount => PointerArgs.ClickCount;

    /// <inheritdoc />
    public override bool Handled
    {
        get => PointerArgs.Handled;
        set => PointerArgs.Handled = value;
    }
}

/// <summary>
/// Routed event arguments carrying keyboard input details from <see cref="MacKeyEventArgs"/>.
/// Synchronizes <see cref="Handled"/> directly with <see cref="KeyArgs"/>.
/// </summary>
public sealed class MacKeyRoutedEventArgs : MacRoutedEventArgs
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacKeyRoutedEventArgs"/> wrapping <paramref name="keyArgs"/>.
    /// </summary>
    /// <param name="keyArgs">Underlying keyboard event payload.</param>
    /// <param name="routedEvent">Optional routed event identifier.</param>
    /// <param name="source">Optional originating source object.</param>
    public MacKeyRoutedEventArgs(
        MacKeyEventArgs keyArgs,
        MacRoutedEvent? routedEvent = null,
        object? source = null)
        : base(routedEvent, source)
    {
        KeyArgs = keyArgs ?? throw new ArgumentNullException(nameof(keyArgs));
    }

    /// <summary>
    /// Initializes a new instance of <see cref="MacKeyRoutedEventArgs"/> with explicit routing metadata
    /// and underlying <paramref name="keyArgs"/>.
    /// </summary>
    /// <param name="routedEvent">Optional routed event identifier.</param>
    /// <param name="source">Optional originating source object.</param>
    /// <param name="keyArgs">Underlying keyboard event payload.</param>
    public MacKeyRoutedEventArgs(
        MacRoutedEvent? routedEvent,
        object? source,
        MacKeyEventArgs keyArgs)
        : this(keyArgs, routedEvent, source)
    {
    }

    /// <summary>
    /// Gets the underlying keyboard event payload.
    /// </summary>
    public MacKeyEventArgs KeyArgs { get; }

    /// <summary>
    /// Gets the logical key associated with this event.
    /// </summary>
    public MacKey Key => KeyArgs.Key;

    /// <summary>
    /// Gets the keyboard modifier flags active when the key event occurred.
    /// </summary>
    public MacKeyModifiers Modifiers => KeyArgs.Modifiers;

    /// <summary>
    /// Gets a value indicating whether this event originated from OS key auto-repeat.
    /// </summary>
    public bool IsRepeat => KeyArgs.IsRepeat;

    /// <inheritdoc />
    public override bool Handled
    {
        get => KeyArgs.Handled;
        set => KeyArgs.Handled = value;
    }
}

/// <summary>
/// Represents an immutable identity token for a routed event registered within MacUI.Sharp.
/// </summary>
public abstract class MacRoutedEvent
{
    /// <summary>
    /// Initializes a new <see cref="MacRoutedEvent"/> descriptor after validating all metadata arguments.
    /// </summary>
    /// <param name="name">Non-empty event name.</param>
    /// <param name="routingStrategy">Routing strategy governing visual-tree propagation.</param>
    /// <param name="ownerType">Declaring type that owns this routed event.</param>
    /// <param name="argsType">Event argument type derived from <see cref="MacRoutedEventArgs"/>.</param>
    protected MacRoutedEvent(
        string name,
        MacRoutingStrategy routingStrategy,
        Type ownerType,
        Type argsType)
    {
        if (name == null)
            throw new ArgumentNullException(nameof(name));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Routed event name cannot be empty or whitespace.", nameof(name));
        if (routingStrategy != MacRoutingStrategy.Tunnel &&
            routingStrategy != MacRoutingStrategy.Bubble &&
            routingStrategy != MacRoutingStrategy.Direct)
        {
            throw new ArgumentOutOfRangeException(
                nameof(routingStrategy),
                routingStrategy,
                "Routing strategy must be Tunnel, Bubble, or Direct.");
        }

        if (ownerType == null)
            throw new ArgumentNullException(nameof(ownerType));
        if (argsType == null)
            throw new ArgumentNullException(nameof(argsType));
        if (!typeof(MacRoutedEventArgs).IsAssignableFrom(argsType))
        {
            throw new ArgumentException(
                "Routed event argument type must derive from MacRoutedEventArgs.",
                nameof(argsType));
        }

        Name = name;
        RoutingStrategy = routingStrategy;
        OwnerType = ownerType;
        ArgsType = argsType;
    }

    /// <summary>
    /// Gets the registered name of this routed event.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the propagation strategy (Tunnel, Bubble, or Direct) for this routed event.
    /// </summary>
    public MacRoutingStrategy RoutingStrategy { get; }

    /// <summary>
    /// Gets the owner type that registered this routed event.
    /// </summary>
    public Type OwnerType { get; }

    /// <summary>
    /// Gets the runtime <see cref="Type"/> of event arguments carried by this routed event.
    /// </summary>
    public Type ArgsType { get; }

    /// <inheritdoc />
    public override string ToString() => $"{OwnerType.Name}.{Name} ({RoutingStrategy})";
}

/// <summary>
/// Strongly typed routed event identifier carrying payloads of type <typeparamref name="TArgs"/>.
/// </summary>
/// <typeparam name="TArgs">Event arguments type derived from <see cref="MacRoutedEventArgs"/>.</typeparam>
public sealed class MacRoutedEvent<TArgs> : MacRoutedEvent
    where TArgs : MacRoutedEventArgs
{
    /// <summary>
    /// Initializes a new strongly typed <see cref="MacRoutedEvent{TArgs}"/> descriptor.
    /// </summary>
    /// <param name="name">Non-empty event name.</param>
    /// <param name="routingStrategy">Routing strategy governing visual-tree propagation.</param>
    /// <param name="ownerType">Declaring type that owns this routed event.</param>
    public MacRoutedEvent(
        string name,
        MacRoutingStrategy routingStrategy,
        Type ownerType)
        : base(name, routingStrategy, ownerType, typeof(TArgs))
    {
    }
}

/// <summary>
/// Factory and built-in registry of framework routed events in MacUI.Sharp.
/// Fully zero-reflection and NativeAOT/trimming safe.
/// </summary>
public static class MacRoutedEvents
{
    /// <summary>
    /// Tunneled pointer button press preview event routed from the window root down to the hit element.
    /// </summary>
    public static readonly MacRoutedEvent<MacPointerRoutedEventArgs> PreviewPointerPressed =
        Register<MacPointerRoutedEventArgs>(
            nameof(PreviewPointerPressed),
            MacRoutingStrategy.Tunnel,
            typeof(MacElement));

    /// <summary>
    /// Bubbling pointer button press event routed from the hit element upward to the window root.
    /// </summary>
    public static readonly MacRoutedEvent<MacPointerRoutedEventArgs> PointerPressed =
        Register<MacPointerRoutedEventArgs>(
            nameof(PointerPressed),
            MacRoutingStrategy.Bubble,
            typeof(MacElement));

    /// <summary>
    /// Tunneled key-down preview event routed from the window root down to the focused element.
    /// </summary>
    public static readonly MacRoutedEvent<MacKeyRoutedEventArgs> PreviewKeyDown =
        Register<MacKeyRoutedEventArgs>(
            nameof(PreviewKeyDown),
            MacRoutingStrategy.Tunnel,
            typeof(MacElement));

    /// <summary>
    /// Bubbling key-down event routed from the focused element upward to the window root.
    /// </summary>
    public static readonly MacRoutedEvent<MacKeyRoutedEventArgs> KeyDown =
        Register<MacKeyRoutedEventArgs>(
            nameof(KeyDown),
            MacRoutingStrategy.Bubble,
            typeof(MacElement));

    /// <summary>
    /// Bubbling click activation event raised by interactive controls.
    /// </summary>
    public static readonly MacRoutedEvent<MacRoutedEventArgs> Click =
        Register<MacRoutedEventArgs>(
            nameof(Click),
            MacRoutingStrategy.Bubble,
            typeof(MacElement));

    /// <summary>
    /// Direct event raised on an element when it acquires keyboard focus.
    /// </summary>
    public static readonly MacRoutedEvent<MacRoutedEventArgs> GotFocus =
        Register<MacRoutedEventArgs>(
            nameof(GotFocus),
            MacRoutingStrategy.Direct,
            typeof(MacElement));

    /// <summary>
    /// Direct event raised on an element when it loses keyboard focus.
    /// </summary>
    public static readonly MacRoutedEvent<MacRoutedEventArgs> LostFocus =
        Register<MacRoutedEventArgs>(
            nameof(LostFocus),
            MacRoutingStrategy.Direct,
            typeof(MacElement));

    /// <summary>
    /// Registers a new strongly typed <see cref="MacRoutedEvent{TArgs}"/> descriptor.
    /// </summary>
    /// <typeparam name="TArgs">Event arguments type derived from <see cref="MacRoutedEventArgs"/>.</typeparam>
    /// <param name="name">Non-empty routed event name.</param>
    /// <param name="routingStrategy">Propagation strategy (Tunnel, Bubble, or Direct).</param>
    /// <param name="ownerType">Declaring owner type for this routed event.</param>
    /// <returns>A newly created immutable <see cref="MacRoutedEvent{TArgs}"/> identifier.</returns>
    public static MacRoutedEvent<TArgs> Register<TArgs>(
        string name,
        MacRoutingStrategy routingStrategy,
        Type ownerType)
        where TArgs : MacRoutedEventArgs
    {
        return new MacRoutedEvent<TArgs>(name, routingStrategy, ownerType);
    }
}

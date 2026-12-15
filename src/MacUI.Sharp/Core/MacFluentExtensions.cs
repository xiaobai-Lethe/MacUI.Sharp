using System.Runtime.CompilerServices;
using System.Windows.Input;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Core;

/// <summary>
/// AntdUI-inspired fluent builder extensions for configuring <see cref="MacElement"/> instances inline.
/// </summary>
public static class MacFluentExtensions
{
    private sealed class PendingGridCell
    {
        public int Row;
        public int Column;
        public int RowSpan;
        public int ColumnSpan;
        public Action? AttachedHandler;
    }

    private static readonly ConditionalWeakTable<MacElement, PendingGridCell> s_pendingGridCells = new();
    private static readonly ConditionalWeakTable<MacElement, PendingGridCell>.CreateValueCallback s_createPendingGridCell =
        static _ => new PendingGridCell();

    public static T WithName<T>(this T element, string? name) where T : MacElement
    {
        element.Name = name;
        return element;
    }

    public static T WithSize<T>(this T element, float width, float height) where T : MacElement
    {
        element.Width = width;
        element.Height = height;
        element.InvalidateMeasure();
        return element;
    }

    public static T WithSize<T>(this T element, MacSize size) where T : MacElement
    {
        element.Width = size.Width;
        element.Height = size.Height;
        element.InvalidateMeasure();
        return element;
    }

    public static T WithWidth<T>(this T element, float width) where T : MacElement
    {
        element.Width = width;
        element.InvalidateMeasure();
        return element;
    }

    public static T WithHeight<T>(this T element, float height) where T : MacElement
    {
        element.Height = height;
        element.InvalidateMeasure();
        return element;
    }

    public static T WithMinSize<T>(this T element, float minWidth, float minHeight) where T : MacElement
    {
        element.MinWidth = minWidth;
        element.MinHeight = minHeight;
        element.InvalidateMeasure();
        return element;
    }

    public static T WithMaxSize<T>(this T element, float maxWidth, float maxHeight) where T : MacElement
    {
        element.MaxWidth = maxWidth;
        element.MaxHeight = maxHeight;
        element.InvalidateMeasure();
        return element;
    }

    public static T WithMargin<T>(this T element, float uniform) where T : MacElement
    {
        element.Margin = new MacThickness(uniform);
        element.InvalidateMeasure();
        return element;
    }

    public static T WithMargin<T>(this T element, float horizontal, float vertical) where T : MacElement
    {
        element.Margin = new MacThickness(horizontal, vertical);
        element.InvalidateMeasure();
        return element;
    }

    public static T WithMargin<T>(this T element, float left, float top, float right, float bottom) where T : MacElement
    {
        element.Margin = new MacThickness(left, top, right, bottom);
        element.InvalidateMeasure();
        return element;
    }

    public static T WithMargin<T>(this T element, MacThickness margin) where T : MacElement
    {
        element.Margin = margin;
        element.InvalidateMeasure();
        return element;
    }

    public static T WithPadding<T>(this T element, float uniform) where T : MacElement
    {
        element.Padding = new MacThickness(uniform);
        element.InvalidateMeasure();
        return element;
    }

    public static T WithPadding<T>(this T element, float horizontal, float vertical) where T : MacElement
    {
        element.Padding = new MacThickness(horizontal, vertical);
        element.InvalidateMeasure();
        return element;
    }

    public static T WithPadding<T>(this T element, float left, float top, float right, float bottom) where T : MacElement
    {
        element.Padding = new MacThickness(left, top, right, bottom);
        element.InvalidateMeasure();
        return element;
    }

    public static T WithPadding<T>(this T element, MacThickness padding) where T : MacElement
    {
        element.Padding = padding;
        element.InvalidateMeasure();
        return element;
    }

    public static T WithOpacity<T>(this T element, float opacity) where T : MacElement
    {
        element.Opacity = opacity;
        return element;
    }

    public static T WithEnabled<T>(this T element, bool isEnabled) where T : MacElement
    {
        element.IsEnabled = isEnabled;
        return element;
    }

    public static T WithVisible<T>(this T element, bool isVisible) where T : MacElement
    {
        element.IsVisible = isVisible;
        return element;
    }

    public static T WithTheme<T>(this T element, MacTheme? theme) where T : MacElement
    {
        element.LocalTheme = theme;
        return element;
    }

    public static T WithCursor<T>(this T element, MacCursorType cursor) where T : MacElement
    {
        element.Cursor = cursor;
        return element;
    }

    public static T WithClipToBounds<T>(this T element, bool clipToBounds = true) where T : MacElement
    {
        element.ClipToBounds = clipToBounds;
        element.InvalidateVisual();
        return element;
    }

    /// <summary>
    /// Sets <see cref="MacElement.HorizontalAlignment"/> within the element's arranged layout slot.
    /// </summary>
    public static T WithHorizontalAlignment<T>(this T element, MacLayoutHorizontalAlignment alignment) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        element.HorizontalAlignment = alignment;
        return element;
    }

    /// <summary>
    /// Sets <see cref="MacElement.VerticalAlignment"/> within the element's arranged layout slot.
    /// </summary>
    public static T WithVerticalAlignment<T>(this T element, MacLayoutVerticalAlignment alignment) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        element.VerticalAlignment = alignment;
        return element;
    }

    /// <summary>
    /// Sets sibling render and hit-test stacking order on both <see cref="MacElement.ZIndex"/>
    /// and <see cref="MacCanvas.SetZIndex(MacElement, int)"/>.
    /// </summary>
    public static T WithZIndex<T>(this T element, int zIndex) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        element.ZIndex = zIndex;
        MacCanvas.SetZIndex(element, zIndex);
        return element;
    }

    /// <summary>
    /// Sets the 2D affine <see cref="MacElement.RenderTransform"/> applied during painting and hit-testing.
    /// </summary>
    public static T WithRenderTransform<T>(this T element, MacTransform2D transform) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        element.RenderTransform = transform;
        return element;
    }

    /// <summary>
    /// Sets both <see cref="MacElement.RenderTransformOrigin"/> and <see cref="MacElement.RenderTransform"/>.
    /// </summary>
    public static T WithRenderTransform<T>(this T element, MacTransform2D transform, MacPoint origin) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        element.RenderTransformOrigin = origin;
        element.RenderTransform = transform;
        return element;
    }

    /// <summary>
    /// Enables or disables drag-and-drop targeting (<see cref="MacElement.AllowDrop"/>).
    /// </summary>
    public static T WithAllowDrop<T>(this T element, bool allowDrop = true) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        element.AllowDrop = allowDrop;
        return element;
    }

    /// <summary>
    /// Attaches an arbitrary user-defined payload (<see cref="MacElement.Tag"/>).
    /// </summary>
    public static T WithTag<T>(this T element, object? tag) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        element.Tag = tag;
        return element;
    }

    /// <summary>
    /// Sets keyboard Tab navigation order (<see cref="MacElement.TabIndex"/>).
    /// </summary>
    public static T WithTabIndex<T>(this T element, int tabIndex) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        element.TabIndex = tabIndex;
        return element;
    }

    /// <summary>
    /// Sets the font slant posture (<see cref="MacLabel.FontSlant"/>).
    /// </summary>
    public static MacLabel WithSlant(this MacLabel label, MacFontSlant slant)
    {
        if (label is null)
            throw new ArgumentNullException(nameof(label));
        label.FontSlant = slant;
        return label;
    }

    /// <summary>
    /// Sets composable text decorations (<see cref="MacLabel.TextDecorations"/>) and optional <see cref="MacLabel.DecorationColor"/>.
    /// </summary>
    public static MacLabel WithDecorations(
        this MacLabel label,
        MacTextDecorations decorations,
        MacColor? decorationColor = null)
    {
        if (label is null)
            throw new ArgumentNullException(nameof(label));
        label.TextDecorations = decorations;
        label.DecorationColor = decorationColor;
        return label;
    }

    /// <summary>
    /// Sets the base Unicode BiDi writing direction (<see cref="MacLabel.FlowDirection"/>).
    /// </summary>
    public static MacLabel WithFlowDirection(this MacLabel label, MacFlowDirection flowDirection)
    {
        if (label is null)
            throw new ArgumentNullException(nameof(label));
        label.FlowDirection = flowDirection;
        return label;
    }

    /// <summary>
    /// Sets optional comma-separated OpenType feature tags (<see cref="MacLabel.OpenTypeFeatures"/>).
    /// </summary>
    public static MacLabel WithOpenTypeFeatures(this MacLabel label, string? openTypeFeatures)
    {
        if (label is null)
            throw new ArgumentNullException(nameof(label));
        label.OpenTypeFeatures = openTypeFeatures;
        return label;
    }

    /// <summary>
    /// Sets the font slant posture (<see cref="MacSelectableText.FontSlant"/>).
    /// </summary>
    public static MacSelectableText WithSlant(this MacSelectableText text, MacFontSlant slant)
    {
        if (text is null)
            throw new ArgumentNullException(nameof(text));
        text.FontSlant = slant;
        return text;
    }

    /// <summary>
    /// Sets composable text decorations (<see cref="MacSelectableText.TextDecorations"/>) and optional <see cref="MacSelectableText.DecorationColor"/>.
    /// </summary>
    public static MacSelectableText WithDecorations(
        this MacSelectableText text,
        MacTextDecorations decorations,
        MacColor? decorationColor = null)
    {
        if (text is null)
            throw new ArgumentNullException(nameof(text));
        text.TextDecorations = decorations;
        text.DecorationColor = decorationColor;
        return text;
    }

    /// <summary>
    /// Sets the base Unicode BiDi writing direction (<see cref="MacSelectableText.FlowDirection"/>).
    /// </summary>
    public static MacSelectableText WithFlowDirection(this MacSelectableText text, MacFlowDirection flowDirection)
    {
        if (text is null)
            throw new ArgumentNullException(nameof(text));
        text.FlowDirection = flowDirection;
        return text;
    }

    /// <summary>
    /// Sets optional comma-separated OpenType feature tags (<see cref="MacSelectableText.OpenTypeFeatures"/>).
    /// </summary>
    public static MacSelectableText WithOpenTypeFeatures(this MacSelectableText text, string? openTypeFeatures)
    {
        if (text is null)
            throw new ArgumentNullException(nameof(text));
        text.OpenTypeFeatures = openTypeFeatures;
        return text;
    }

    /// <summary>
    /// Sets the font slant posture (<see cref="MacSearchHighlightText.FontSlant"/>).
    /// </summary>
    public static MacSearchHighlightText WithSlant(this MacSearchHighlightText text, MacFontSlant slant)
    {
        if (text is null)
            throw new ArgumentNullException(nameof(text));
        text.FontSlant = slant;
        return text;
    }

    /// <summary>
    /// Sets composable text decorations (<see cref="MacSearchHighlightText.TextDecorations"/>) and optional <see cref="MacSearchHighlightText.DecorationColor"/>.
    /// </summary>
    public static MacSearchHighlightText WithDecorations(
        this MacSearchHighlightText text,
        MacTextDecorations decorations,
        MacColor? decorationColor = null)
    {
        if (text is null)
            throw new ArgumentNullException(nameof(text));
        text.TextDecorations = decorations;
        text.DecorationColor = decorationColor;
        return text;
    }

    /// <summary>
    /// Sets the base Unicode BiDi writing direction (<see cref="MacSearchHighlightText.FlowDirection"/>).
    /// </summary>
    public static MacSearchHighlightText WithFlowDirection(this MacSearchHighlightText text, MacFlowDirection flowDirection)
    {
        if (text is null)
            throw new ArgumentNullException(nameof(text));
        text.FlowDirection = flowDirection;
        return text;
    }

    /// <summary>
    /// Sets optional comma-separated OpenType feature tags (<see cref="MacSearchHighlightText.OpenTypeFeatures"/>).
    /// </summary>
    public static MacSearchHighlightText WithOpenTypeFeatures(this MacSearchHighlightText text, string? openTypeFeatures)
    {
        if (text is null)
            throw new ArgumentNullException(nameof(text));
        text.OpenTypeFeatures = openTypeFeatures;
        return text;
    }

    // =========================================================================
    // Core MacElement Fluent Builders (Accessibility, Tooltips, Styling, Input)
    // =========================================================================

    /// <summary>
    /// Sets the stable UI automation identifier (<see cref="MacElement.AutomationId"/>) for accessibility and UI test queries.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Target element to configure.</param>
    /// <param name="automationId">Automation identifier, or <see langword="null"/> to clear it.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T WithAutomationId<T>(this T element, string? automationId) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        element.AutomationId = automationId;
        return element;
    }

    /// <summary>
    /// Sets the screen-reader live-region politeness hint (<see cref="MacElement.AccessibilityLiveRegion"/>),
    /// such as <c>"polite"</c> or <c>"assertive"</c>.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Target element to configure.</param>
    /// <param name="politeness">Live-region politeness value, or <see langword="null"/> to clear it.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T WithLiveRegion<T>(this T element, string? politeness) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        element.AccessibilityLiveRegion = politeness;
        return element;
    }

    /// <summary>
    /// Configures the managed hover tooltip text (<see cref="MacElement.Tooltip"/>), optional keyboard shortcut hint
    /// (<see cref="MacElement.TooltipShortcut"/>), and preferred bubble placement (<see cref="MacElement.TooltipPlacement"/>).
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Target element to configure.</param>
    /// <param name="text">Tooltip body text, or <see langword="null"/> to clear the tooltip.</param>
    /// <param name="shortcut">Optional keyboard shortcut hint (for example <c>"Ctrl+S"</c> or <c>"⌘S"</c>).</param>
    /// <param name="placement">Preferred placement relative to <paramref name="element"/> (defaults to <see cref="MacTooltipPlacement.Auto"/>).</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T WithTooltip<T>(
        this T element,
        string? text,
        string? shortcut = null,
        MacTooltipPlacement placement = MacTooltipPlacement.Auto) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        element.Tooltip = text;
        element.TooltipShortcut = shortcut;
        element.TooltipPlacement = placement;
        return element;
    }

    /// <summary>
    /// Attaches one or more style class names to <paramref name="element"/> via <see cref="MacElement.AddClass(string)"/>.
    /// Null or whitespace class names are ignored safely.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Target element to configure.</param>
    /// <param name="classes">Style class names to attach.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T WithClass<T>(this T element, params string[] classes) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));

        if (classes is null)
            return element;

        for (int i = 0; i < classes.Length; i++)
        {
            string? className = classes[i];
            if (!string.IsNullOrWhiteSpace(className))
                element.AddClass(className!);
        }

        return element;
    }

    /// <summary>
    /// Assigns a scoped <see cref="MacStyleSheet"/> (<see cref="MacElement.StyleSheet"/>) to <paramref name="element"/> and its subtree.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Target element to configure.</param>
    /// <param name="styleSheet">Stylesheet to apply to this subtree, or <see langword="null"/> to detach.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T WithStyleSheet<T>(this T element, MacStyleSheet? styleSheet) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        element.StyleSheet = styleSheet;
        return element;
    }

    /// <summary>
    /// Registers a strongly typed routed event handler on <paramref name="element"/> via <see cref="MacElement.AddHandler{TArgs}"/>.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <typeparam name="TArgs">Event argument type derived from <see cref="MacRoutedEventArgs"/>.</typeparam>
    /// <param name="element">Target element to subscribe on.</param>
    /// <param name="routedEvent">Routed event identifier to handle.</param>
    /// <param name="handler">Callback receiving the handling <see cref="MacElement"/> and typed event payload.</param>
    /// <param name="handledEventsToo">When <see langword="true"/>, invokes <paramref name="handler"/> even if the event was already marked handled.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T WithEventHandler<T, TArgs>(
        this T element,
        MacRoutedEvent<TArgs> routedEvent,
        Action<MacElement, TArgs> handler,
        bool handledEventsToo = false)
        where T : MacElement
        where TArgs : MacRoutedEventArgs
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        if (routedEvent is null)
            throw new ArgumentNullException(nameof(routedEvent));
        if (handler is null)
            throw new ArgumentNullException(nameof(handler));

        element.AddHandler(
            routedEvent,
            (sender, args) => handler(sender as MacElement ?? element, args),
            handledEventsToo);
        return element;
    }

    /// <summary>
    /// Adds a single-step <see cref="MacKeyBinding"/> to <see cref="MacElement.InputBindings"/> that invokes
    /// <paramref name="command"/> when <paramref name="gesture"/> is pressed.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Target element owning the input binding.</param>
    /// <param name="gesture">Single-step keyboard gesture that triggers <paramref name="command"/>.</param>
    /// <param name="command"><see cref="ICommand"/> to invoke when matched.</param>
    /// <param name="parameter">Optional command parameter passed to <see cref="ICommand.CanExecute"/> and <see cref="ICommand.Execute"/>.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T WithKeyBinding<T>(
        this T element,
        MacKeyGesture gesture,
        ICommand command,
        object? parameter = null) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        if (command is null)
            throw new ArgumentNullException(nameof(command));

        element.InputBindings.Add(new MacKeyBinding(gesture, command, parameter));
        return element;
    }

    /// <summary>
    /// Adds a single-step <see cref="MacKeyBinding"/> to <see cref="MacElement.InputBindings"/> backed by a
    /// <see cref="MacRelayCommand"/> invoking <paramref name="execute"/> when <paramref name="gesture"/> is pressed.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Target element owning the input binding.</param>
    /// <param name="gesture">Single-step keyboard gesture that triggers <paramref name="execute"/>.</param>
    /// <param name="execute">Callback invoked when the gesture matches.</param>
    /// <param name="canExecute">Optional predicate controlling whether the binding can execute.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T WithKeyBinding<T>(
        this T element,
        MacKeyGesture gesture,
        Action execute,
        Func<bool>? canExecute = null) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        if (execute is null)
            throw new ArgumentNullException(nameof(execute));

        element.InputBindings.Add(new MacKeyBinding(gesture, new MacRelayCommand(execute, canExecute)));
        return element;
    }

    /// <summary>
    /// Adds a single-step or two-step chord <see cref="MacKeyBinding"/> to <see cref="MacElement.InputBindings"/>
    /// that invokes <paramref name="command"/> when <paramref name="chord"/> is matched.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Target element owning the input binding.</param>
    /// <param name="chord">Keyboard chord sequence that triggers <paramref name="command"/>.</param>
    /// <param name="command"><see cref="ICommand"/> to invoke when matched.</param>
    /// <param name="parameter">Optional command parameter passed to <see cref="ICommand.CanExecute"/> and <see cref="ICommand.Execute"/>.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T WithKeyChord<T>(
        this T element,
        MacKeyChord chord,
        ICommand command,
        object? parameter = null) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        if (chord is null)
            throw new ArgumentNullException(nameof(chord));
        if (command is null)
            throw new ArgumentNullException(nameof(command));

        element.InputBindings.Add(new MacKeyBinding(chord, command, parameter));
        return element;
    }

    /// <summary>
    /// Adds a single-step or two-step chord <see cref="MacKeyBinding"/> to <see cref="MacElement.InputBindings"/>
    /// backed by a <see cref="MacRelayCommand"/> invoking <paramref name="execute"/> when <paramref name="chord"/> is matched.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Target element owning the input binding.</param>
    /// <param name="chord">Keyboard chord sequence that triggers <paramref name="execute"/>.</param>
    /// <param name="execute">Callback invoked when the chord matches.</param>
    /// <param name="canExecute">Optional predicate controlling whether the binding can execute.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T WithKeyChord<T>(
        this T element,
        MacKeyChord chord,
        Action execute,
        Func<bool>? canExecute = null) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        if (chord is null)
            throw new ArgumentNullException(nameof(chord));
        if (execute is null)
            throw new ArgumentNullException(nameof(execute));

        element.InputBindings.Add(new MacKeyBinding(chord, new MacRelayCommand(execute, canExecute)));
        return element;
    }

    // =========================================================================
    // Layout Fluent Builders (MacCanvas, MacGrid, MacGridSplitter)
    // =========================================================================

    /// <summary>
    /// Sets the attached <see cref="MacCanvas"/> left offset via <see cref="MacCanvas.SetLeft(MacElement, float)"/>.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Child element to position.</param>
    /// <param name="left">Left inset in DIPs, or <see cref="float.NaN"/> to clear.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T AtLeft<T>(this T element, float left) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        MacCanvas.SetLeft(element, left);
        return element;
    }

    /// <summary>
    /// Sets the attached <see cref="MacCanvas"/> top offset via <see cref="MacCanvas.SetTop(MacElement, float)"/>.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Child element to position.</param>
    /// <param name="top">Top inset in DIPs, or <see cref="float.NaN"/> to clear.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T AtTop<T>(this T element, float top) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        MacCanvas.SetTop(element, top);
        return element;
    }

    /// <summary>
    /// Sets the attached <see cref="MacCanvas"/> right offset via <see cref="MacCanvas.SetRight(MacElement, float)"/>.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Child element to position.</param>
    /// <param name="right">Right inset in DIPs, or <see cref="float.NaN"/> to clear.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T AtRight<T>(this T element, float right) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        MacCanvas.SetRight(element, right);
        return element;
    }

    /// <summary>
    /// Sets the attached <see cref="MacCanvas"/> bottom offset via <see cref="MacCanvas.SetBottom(MacElement, float)"/>.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Child element to position.</param>
    /// <param name="bottom">Bottom inset in DIPs, or <see cref="float.NaN"/> to clear.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T AtBottom<T>(this T element, float bottom) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        MacCanvas.SetBottom(element, bottom);
        return element;
    }

    /// <summary>
    /// Sets both attached <see cref="MacCanvas"/> left and top offsets via
    /// <see cref="MacCanvas.SetLeft(MacElement, float)"/> and <see cref="MacCanvas.SetTop(MacElement, float)"/>.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Child element to position.</param>
    /// <param name="left">Left inset in DIPs.</param>
    /// <param name="top">Top inset in DIPs.</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T AtPosition<T>(this T element, float left, float top) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        MacCanvas.SetLeft(element, left);
        MacCanvas.SetTop(element, top);
        return element;
    }

    /// <summary>
    /// Places <paramref name="element"/> at the specified row, column, and span within its parent <see cref="MacGrid"/>
    /// via <see cref="MacGrid.SetPosition(MacElement, int, int, int, int)"/>.
    /// When called before <paramref name="element"/> is parented to a <see cref="MacGrid"/>, the placement is applied
    /// automatically when the element attaches to a visual tree inside a <see cref="MacGrid"/>.
    /// </summary>
    /// <typeparam name="T">Concrete <see cref="MacElement"/> type.</typeparam>
    /// <param name="element">Child element to position inside a <see cref="MacGrid"/>.</param>
    /// <param name="row">Zero-based row index (clamped to at least <c>0</c>).</param>
    /// <param name="column">Zero-based column index (clamped to at least <c>0</c>).</param>
    /// <param name="rowSpan">Number of rows spanned (clamped to at least <c>1</c>).</param>
    /// <param name="columnSpan">Number of columns spanned (clamped to at least <c>1</c>).</param>
    /// <returns>The configured <paramref name="element"/> instance for fluent chaining.</returns>
    public static T InGridCell<T>(
        this T element,
        int row,
        int column,
        int rowSpan = 1,
        int columnSpan = 1) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));

        int safeRow = Math.Max(0, row);
        int safeColumn = Math.Max(0, column);
        int safeRowSpan = Math.Max(1, rowSpan);
        int safeColumnSpan = Math.Max(1, columnSpan);

        if (element.Parent is MacGrid parentGrid)
        {
            ClearPendingGridCell(element);
            parentGrid.SetPosition(element, safeRow, safeColumn, safeRowSpan, safeColumnSpan);
            return element;
        }

        PendingGridCell pending = s_pendingGridCells.GetValue(element, s_createPendingGridCell);
        pending.Row = safeRow;
        pending.Column = safeColumn;
        pending.RowSpan = safeRowSpan;
        pending.ColumnSpan = safeColumnSpan;

        if (pending.AttachedHandler is null)
        {
            var weakElement = new WeakReference<MacElement>(element);
            Action? onAttached = null;
            onAttached = () =>
            {
                if (!weakElement.TryGetTarget(out MacElement? target) || target is null)
                    return;

                if (onAttached is not null)
                    target.AttachedToVisualTree -= onAttached;

                if (s_pendingGridCells.TryGetValue(target, out PendingGridCell? state) && state is not null)
                {
                    if (ReferenceEquals(state.AttachedHandler, onAttached))
                        state.AttachedHandler = null;

                    if (target.Parent is MacGrid attachedGrid)
                        attachedGrid.SetPosition(target, state.Row, state.Column, state.RowSpan, state.ColumnSpan);

                    s_pendingGridCells.Remove(target);
                }
            };

            pending.AttachedHandler = onAttached;
            element.AttachedToVisualTree += onAttached;
        }

        return element;
    }

    private static void ClearPendingGridCell(MacElement element)
    {
        if (s_pendingGridCells.TryGetValue(element, out PendingGridCell? existing) && existing is not null)
        {
            if (existing.AttachedHandler is not null)
            {
                element.AttachedToVisualTree -= existing.AttachedHandler;
                existing.AttachedHandler = null;
            }

            s_pendingGridCells.Remove(element);
        }
    }

    /// <summary>
    /// Sets the resize axis (<see cref="MacGridSplitter.ResizeDirection"/>) of a <see cref="MacGridSplitter"/>.
    /// </summary>
    /// <param name="splitter">Target grid splitter to configure.</param>
    /// <param name="direction">Axis resized by the splitter (<see cref="MacGridResizeDirection.Auto"/>, <see cref="MacGridResizeDirection.Columns"/>, or <see cref="MacGridResizeDirection.Rows"/>).</param>
    /// <returns>The configured <paramref name="splitter"/> instance for fluent chaining.</returns>
    public static MacGridSplitter WithSplitterDirection(
        this MacGridSplitter splitter,
        MacGridResizeDirection direction)
    {
        if (splitter is null)
            throw new ArgumentNullException(nameof(splitter));
        splitter.ResizeDirection = direction;
        return splitter;
    }

    /// <summary>
    /// Sets the arrow-key step distance in DIPs (<see cref="MacGridSplitter.KeyboardIncrement"/>) of a <see cref="MacGridSplitter"/>.
    /// </summary>
    /// <param name="splitter">Target grid splitter to configure.</param>
    /// <param name="increment">Step increment in DIPs per arrow key press.</param>
    /// <returns>The configured <paramref name="splitter"/> instance for fluent chaining.</returns>
    public static MacGridSplitter WithKeyboardIncrement(
        this MacGridSplitter splitter,
        float increment)
    {
        if (splitter is null)
            throw new ArgumentNullException(nameof(splitter));
        splitter.KeyboardIncrement = increment;
        return splitter;
    }

    // =========================================================================
    // Series 0.6-0.9 Control Fluent Builders
    // =========================================================================

    /// <summary>
    /// Sets the multi-span rich text content (<see cref="MacRichTextBlock.FormattedText"/>) on a <see cref="MacRichTextBlock"/>.
    /// </summary>
    /// <param name="richText">Target rich text block to configure.</param>
    /// <param name="formattedText">Formatted inline span sequence, or <see langword="null"/> to reset to an empty <see cref="MacFormattedText"/>.</param>
    /// <returns>The configured <paramref name="richText"/> instance for fluent chaining.</returns>
    public static MacRichTextBlock WithFormattedText(
        this MacRichTextBlock richText,
        MacFormattedText? formattedText)
    {
        if (richText is null)
            throw new ArgumentNullException(nameof(richText));
        richText.FormattedText = formattedText ?? new MacFormattedText();
        return richText;
    }

    /// <summary>
    /// Enables or disables interactive text selection and clipboard copy (<see cref="MacRichTextBlock.IsSelectable"/>)
    /// on a <see cref="MacRichTextBlock"/>.
    /// </summary>
    /// <param name="richText">Target rich text block to configure.</param>
    /// <param name="allowSelection"><see langword="true"/> to allow pointer and keyboard text selection; otherwise <see langword="false"/>.</param>
    /// <returns>The configured <paramref name="richText"/> instance for fluent chaining.</returns>
    public static MacRichTextBlock WithAllowSelection(
        this MacRichTextBlock richText,
        bool allowSelection = true)
    {
        if (richText is null)
            throw new ArgumentNullException(nameof(richText));
        richText.IsSelectable = allowSelection;
        return richText;
    }

    /// <summary>
    /// Sets the custom vector draw callback (<see cref="MacDrawingSurface.OnDraw"/>) on a <see cref="MacDrawingSurface"/>.
    /// </summary>
    /// <param name="surface">Target drawing surface to configure.</param>
    /// <param name="callback">Callback receiving the active <see cref="IMacCanvas"/> and local <see cref="MacRect"/> bounds, or <see langword="null"/> to clear.</param>
    /// <returns>The configured <paramref name="surface"/> instance for fluent chaining.</returns>
    public static MacDrawingSurface WithRenderCallback(
        this MacDrawingSurface surface,
        Action<IMacCanvas, MacRect>? callback)
    {
        if (surface is null)
            throw new ArgumentNullException(nameof(surface));
        surface.OnDraw = callback;
        return surface;
    }

    /// <summary>
    /// Sets the time-driven animated draw callback (<see cref="MacDrawingSurface.OnAnimatedDraw"/>) and playback state
    /// (<see cref="MacDrawingSurface.IsAnimating"/>) on a <see cref="MacDrawingSurface"/>.
    /// </summary>
    /// <param name="surface">Target drawing surface to configure.</param>
    /// <param name="callback">Callback receiving the active <see cref="IMacCanvas"/>, local <see cref="MacRect"/> bounds, and cumulative elapsed seconds, or <see langword="null"/> to clear.</param>
    /// <param name="isAnimating">Whether continuous animation playback is enabled when <paramref name="callback"/> is non-null (defaults to <see langword="true"/>).</param>
    /// <returns>The configured <paramref name="surface"/> instance for fluent chaining.</returns>
    public static MacDrawingSurface WithAnimatedRenderCallback(
        this MacDrawingSurface surface,
        Action<IMacCanvas, MacRect, double>? callback,
        bool isAnimating = true)
    {
        if (surface is null)
            throw new ArgumentNullException(nameof(surface));
        surface.OnAnimatedDraw = callback;
        surface.IsAnimating = callback is not null && isAnimating;
        return surface;
    }

    /// <summary>
    /// Sets the target document URI (<see cref="MacWebView.Source"/>) on a <see cref="MacWebView"/>.
    /// </summary>
    /// <param name="webView">Target web view to configure.</param>
    /// <param name="source">Absolute document URI to navigate to, or <see langword="null"/> to clear the current source.</param>
    /// <returns>The configured <paramref name="webView"/> instance for fluent chaining.</returns>
    public static MacWebView WithSource(this MacWebView webView, Uri? source)
    {
        if (webView is null)
            throw new ArgumentNullException(nameof(webView));
        webView.Source = source;
        return webView;
    }

    /// <summary>
    /// Navigates a <see cref="MacWebView"/> to <paramref name="url"/> via <see cref="MacWebView.Navigate(string)"/>,
    /// or clears <see cref="MacWebView.Source"/> when <paramref name="url"/> is null or whitespace.
    /// </summary>
    /// <param name="webView">Target web view to configure.</param>
    /// <param name="url">URL or bare hostname string to navigate to.</param>
    /// <returns>The configured <paramref name="webView"/> instance for fluent chaining.</returns>
    public static MacWebView WithSource(this MacWebView webView, string url)
    {
        if (webView is null)
            throw new ArgumentNullException(nameof(webView));

        if (string.IsNullOrWhiteSpace(url))
            webView.Source = null;
        else
            webView.Navigate(url);

        return webView;
    }

    /// <summary>
    /// Loads inline HTML content into a <see cref="MacWebView"/> via <see cref="MacWebView.NavigateToString(string, Uri)"/>.
    /// </summary>
    /// <param name="webView">Target web view to configure.</param>
    /// <param name="html">Inline HTML document or fragment markup.</param>
    /// <param name="baseUri">Optional absolute base URI associated with the inline document.</param>
    /// <returns>The configured <paramref name="webView"/> instance for fluent chaining.</returns>
    public static MacWebView WithHtml(this MacWebView webView, string html, Uri? baseUri = null)
    {
        if (webView is null)
            throw new ArgumentNullException(nameof(webView));
        webView.NavigateToString(html ?? string.Empty, baseUri);
        return webView;
    }

    /// <summary>
    /// Shows or hides the Safari-style top address chrome bar (<see cref="MacWebView.ShowAddressChrome"/>) on a <see cref="MacWebView"/>.
    /// </summary>
    /// <param name="webView">Target web view to configure.</param>
    /// <param name="show"><see langword="true"/> to display the top address bar; otherwise <see langword="false"/>.</param>
    /// <returns>The configured <paramref name="webView"/> instance for fluent chaining.</returns>
    public static MacWebView WithAddressChrome(this MacWebView webView, bool show = true)
    {
        if (webView is null)
            throw new ArgumentNullException(nameof(webView));
        webView.ShowAddressChrome = show;
        return webView;
    }

    /// <summary>
    /// Sets the page zoom magnification factor (<see cref="MacWebView.ZoomFactor"/>) on a <see cref="MacWebView"/>.
    /// </summary>
    /// <param name="webView">Target web view to configure.</param>
    /// <param name="zoomFactor">Zoom factor clamped to <c>[0.25 .. 5.0]</c>.</param>
    /// <returns>The configured <paramref name="webView"/> instance for fluent chaining.</returns>
    public static MacWebView WithZoomFactor(this MacWebView webView, double zoomFactor)
    {
        if (webView is null)
            throw new ArgumentNullException(nameof(webView));
        webView.ZoomFactor = zoomFactor;
        return webView;
    }

    /// <summary>
    /// Sets the selected date and time (<see cref="MacDateTimePicker.SelectedDateTime"/>) on a <see cref="MacDateTimePicker"/>.
    /// </summary>
    /// <param name="picker">Target date-time picker to configure.</param>
    /// <param name="selectedDateTime">Selected date and time, or <see langword="null"/> to clear the selection.</param>
    /// <returns>The configured <paramref name="picker"/> instance for fluent chaining.</returns>
    public static MacDateTimePicker WithSelectedDateTime(
        this MacDateTimePicker picker,
        DateTime? selectedDateTime)
    {
        if (picker is null)
            throw new ArgumentNullException(nameof(picker));
        picker.SelectedDateTime = selectedDateTime;
        return picker;
    }

    /// <summary>
    /// Sets the inclusive minimum and maximum selectable date-time bounds
    /// (<see cref="MacDateTimePicker.MinDateTime"/> and <see cref="MacDateTimePicker.MaxDateTime"/>)
    /// on a <see cref="MacDateTimePicker"/>.
    /// </summary>
    /// <param name="picker">Target date-time picker to configure.</param>
    /// <param name="minDateTime">Optional inclusive minimum date-time bound.</param>
    /// <param name="maxDateTime">Optional inclusive maximum date-time bound.</param>
    /// <returns>The configured <paramref name="picker"/> instance for fluent chaining.</returns>
    public static MacDateTimePicker WithDateTimeRange(
        this MacDateTimePicker picker,
        DateTime? minDateTime,
        DateTime? maxDateTime)
    {
        if (picker is null)
            throw new ArgumentNullException(nameof(picker));

        if (minDateTime.HasValue && picker.MaxDateTime.HasValue && minDateTime.Value > picker.MaxDateTime.Value)
        {
            picker.MaxDateTime = maxDateTime;
            picker.MinDateTime = minDateTime;
        }
        else
        {
            picker.MinDateTime = minDateTime;
            picker.MaxDateTime = maxDateTime;
        }

        return picker;
    }

    /// <summary>
    /// Configures display format (<see cref="MacDateTimePicker.Format"/>), 24-hour/12-hour clock mode
    /// (<see cref="MacDateTimePicker.Use24HourFormat"/>), and seconds visibility (<see cref="MacDateTimePicker.ShowSeconds"/>)
    /// on a <see cref="MacDateTimePicker"/>.
    /// </summary>
    /// <param name="picker">Target date-time picker to configure.</param>
    /// <param name="format">Date-time format pattern (for example <c>"yyyy-MM-dd HH:mm"</c>).</param>
    /// <param name="use24Hour"><see langword="true"/> for 24-hour display; <see langword="false"/> for 12-hour AM/PM display.</param>
    /// <param name="showSeconds"><see langword="true"/> to display and allow stepping seconds; otherwise <see langword="false"/>.</param>
    /// <returns>The configured <paramref name="picker"/> instance for fluent chaining.</returns>
    public static MacDateTimePicker WithDateTimeFormat(
        this MacDateTimePicker picker,
        string format,
        bool use24Hour = true,
        bool showSeconds = false)
    {
        if (picker is null)
            throw new ArgumentNullException(nameof(picker));
        picker.Format = format ?? string.Empty;
        picker.Use24HourFormat = use24Hour;
        picker.ShowSeconds = showSeconds;
        return picker;
    }

    /// <summary>
    /// Enables or disables the inline clear button and popup clear action (<see cref="MacDateTimePicker.IsClearable"/>)
    /// on a <see cref="MacDateTimePicker"/>.
    /// </summary>
    /// <param name="picker">Target date-time picker to configure.</param>
    /// <param name="isClearable"><see langword="true"/> to allow clearing the selected value; otherwise <see langword="false"/>.</param>
    /// <returns>The configured <paramref name="picker"/> instance for fluent chaining.</returns>
    public static MacDateTimePicker WithClearable(
        this MacDateTimePicker picker,
        bool isClearable = true)
    {
        if (picker is null)
            throw new ArgumentNullException(nameof(picker));
        picker.IsClearable = isClearable;
        return picker;
    }

    /// <summary>
    /// Shows or hides the trailing <c>+</c> new-tab button (<see cref="MacTabStrip.ShowAddButton"/>) on a <see cref="MacTabStrip"/>.
    /// </summary>
    /// <param name="tabStrip">Target tab strip to configure.</param>
    /// <param name="showAddButton"><see langword="true"/> to display the add button; otherwise <see langword="false"/>.</param>
    /// <returns>The configured <paramref name="tabStrip"/> instance for fluent chaining.</returns>
    public static MacTabStrip WithShowAddButton(this MacTabStrip tabStrip, bool showAddButton = true)
    {
        if (tabStrip is null)
            throw new ArgumentNullException(nameof(tabStrip));
        tabStrip.ShowAddButton = showAddButton;
        return tabStrip;
    }

    /// <summary>
    /// Enables or disables horizontal pointer drag-reordering (<see cref="MacTabStrip.AllowTabReorder"/>) on a <see cref="MacTabStrip"/>.
    /// </summary>
    /// <param name="tabStrip">Target tab strip to configure.</param>
    /// <param name="allowTabReorder"><see langword="true"/> to allow drag-reordering tabs; otherwise <see langword="false"/>.</param>
    /// <returns>The configured <paramref name="tabStrip"/> instance for fluent chaining.</returns>
    public static MacTabStrip WithAllowTabReorder(this MacTabStrip tabStrip, bool allowTabReorder = true)
    {
        if (tabStrip is null)
            throw new ArgumentNullException(nameof(tabStrip));
        tabStrip.AllowTabReorder = allowTabReorder;
        return tabStrip;
    }

    /// <summary>
    /// Enables or disables vertical tab tear-off gestures (<see cref="MacTabStrip.AllowTearOff"/>) on a <see cref="MacTabStrip"/>.
    /// </summary>
    /// <param name="tabStrip">Target tab strip to configure.</param>
    /// <param name="allowTearOff"><see langword="true"/> to allow vertical tab tear-off; otherwise <see langword="false"/>.</param>
    /// <returns>The configured <paramref name="tabStrip"/> instance for fluent chaining.</returns>
    public static MacTabStrip WithAllowTearOff(this MacTabStrip tabStrip, bool allowTearOff = true)
    {
        if (tabStrip is null)
            throw new ArgumentNullException(nameof(tabStrip));
        tabStrip.AllowTearOff = allowTearOff;
        return tabStrip;
    }

    /// <summary>
    /// Sets the target card width (<see cref="MacCollectionView.ItemWidth"/>) and uniform card height
    /// (<see cref="MacCollectionView.ItemHeight"/>) on a <see cref="MacCollectionView"/>.
    /// </summary>
    /// <param name="collectionView">Target collection view to configure.</param>
    /// <param name="width">Target minimum card width in DIPs.</param>
    /// <param name="height">Uniform card height in DIPs.</param>
    /// <returns>The configured <paramref name="collectionView"/> instance for fluent chaining.</returns>
    public static MacCollectionView WithItemSize(
        this MacCollectionView collectionView,
        float width,
        float height)
    {
        if (collectionView is null)
            throw new ArgumentNullException(nameof(collectionView));
        collectionView.ItemWidth = width;
        collectionView.ItemHeight = height;
        return collectionView;
    }

    /// <summary>
    /// Sets the horizontal column gap (<see cref="MacCollectionView.ColumnSpacing"/>) and vertical row gap
    /// (<see cref="MacCollectionView.RowSpacing"/>) on a <see cref="MacCollectionView"/>.
    /// </summary>
    /// <param name="collectionView">Target collection view to configure.</param>
    /// <param name="columnSpacing">Horizontal gap between adjacent card columns in DIPs.</param>
    /// <param name="rowSpacing">Vertical gap between adjacent card rows in DIPs.</param>
    /// <returns>The configured <paramref name="collectionView"/> instance for fluent chaining.</returns>
    public static MacCollectionView WithGridSpacing(
        this MacCollectionView collectionView,
        float columnSpacing,
        float rowSpacing)
    {
        if (collectionView is null)
            throw new ArgumentNullException(nameof(collectionView));
        collectionView.ColumnSpacing = columnSpacing;
        collectionView.RowSpacing = rowSpacing;
        return collectionView;
    }

    /// <summary>
    /// Sets an optional fixed column count (<see cref="MacCollectionView.FixedColumnCount"/>) on a <see cref="MacCollectionView"/>.
    /// Pass <see langword="null"/> to restore responsive auto-column layout.
    /// </summary>
    /// <param name="collectionView">Target collection view to configure.</param>
    /// <param name="fixedColumns">Fixed column count (<c>&gt;= 1</c>), or <see langword="null"/> for responsive columns.</param>
    /// <returns>The configured <paramref name="collectionView"/> instance for fluent chaining.</returns>
    public static MacCollectionView WithFixedColumns(
        this MacCollectionView collectionView,
        int? fixedColumns)
    {
        if (collectionView is null)
            throw new ArgumentNullException(nameof(collectionView));
        collectionView.FixedColumnCount = fixedColumns;
        return collectionView;
    }

    /// <summary>
    /// Enables or disables interactive column header drag-reordering (<see cref="MacDataGrid.AllowColumnReorder"/>)
    /// on a <see cref="MacDataGrid"/>.
    /// </summary>
    /// <param name="dataGrid">Target data grid to configure.</param>
    /// <param name="allowColumnReorder"><see langword="true"/> to allow column drag-reordering; otherwise <see langword="false"/>.</param>
    /// <returns>The configured <paramref name="dataGrid"/> instance for fluent chaining.</returns>
    public static MacDataGrid WithAllowColumnReorder(
        this MacDataGrid dataGrid,
        bool allowColumnReorder = true)
    {
        if (dataGrid is null)
            throw new ArgumentNullException(nameof(dataGrid));
        dataGrid.AllowColumnReorder = allowColumnReorder;
        return dataGrid;
    }

    /// <summary>
    /// Assigns the context menu opened automatically on row right-click (<see cref="MacDataGrid.RowContextMenu"/>)
    /// on a <see cref="MacDataGrid"/>.
    /// </summary>
    /// <param name="dataGrid">Target data grid to configure.</param>
    /// <param name="contextMenu">Context menu to display for right-clicked rows, or <see langword="null"/> to clear.</param>
    /// <returns>The configured <paramref name="dataGrid"/> instance for fluent chaining.</returns>
    public static MacDataGrid WithRowContextMenu(
        this MacDataGrid dataGrid,
        MacContextMenu? contextMenu)
    {
        if (dataGrid is null)
            throw new ArgumentNullException(nameof(dataGrid));
        dataGrid.RowContextMenu = contextMenu;
        return dataGrid;
    }

    /// <summary>
    /// Sets the row selection cardinality mode (<see cref="MacSelectionModel.SelectionMode"/> on <see cref="MacDataGrid.Selection"/>)
    /// for a <see cref="MacDataGrid"/>.
    /// </summary>
    /// <param name="dataGrid">Target data grid to configure.</param>
    /// <param name="selectionMode">Row selection mode (<see cref="MacSelectionMode.Single"/>, <see cref="MacSelectionMode.Multiple"/>, or <see cref="MacSelectionMode.None"/>).</param>
    /// <returns>The configured <paramref name="dataGrid"/> instance for fluent chaining.</returns>
    public static MacDataGrid WithSelectionMode(
        this MacDataGrid dataGrid,
        MacSelectionMode selectionMode)
    {
        if (dataGrid is null)
            throw new ArgumentNullException(nameof(dataGrid));
        dataGrid.Selection.SelectionMode = selectionMode;
        return dataGrid;
    }

    /// <summary>
    /// Sets the active visualization mode (<see cref="MacChart.ChartType"/>) on a <see cref="MacChart"/>.
    /// </summary>
    /// <param name="chart">Target chart to configure.</param>
    /// <param name="chartType">Chart visualization mode.</param>
    /// <returns>The configured <paramref name="chart"/> instance for fluent chaining.</returns>
    public static MacChart WithChartType(this MacChart chart, MacChartType chartType)
    {
        if (chart is null)
            throw new ArgumentNullException(nameof(chart));
        chart.ChartType = chartType;
        return chart;
    }

    /// <summary>
    /// Configures the right-side secondary Y-axis visibility (<see cref="MacChart.ShowSecondaryYAxis"/>)
    /// and optional title (<see cref="MacChart.SecondaryYAxisTitle"/>) on a <see cref="MacChart"/>.
    /// </summary>
    /// <param name="chart">Target chart to configure.</param>
    /// <param name="show"><see langword="true"/> to show the secondary Y-axis; otherwise <see langword="false"/>.</param>
    /// <param name="title">Optional title rendered along the secondary Y-axis.</param>
    /// <returns>The configured <paramref name="chart"/> instance for fluent chaining.</returns>
    public static MacChart WithSecondaryYAxis(
        this MacChart chart,
        bool show = true,
        string? title = null)
    {
        if (chart is null)
            throw new ArgumentNullException(nameof(chart));
        chart.ShowSecondaryYAxis = show;
        chart.SecondaryYAxisTitle = title;
        return chart;
    }

    /// <summary>
    /// Enables or disables interactive X-axis zooming and horizontal drag-panning (<see cref="MacChart.AllowZoomAndPan"/>)
    /// on a <see cref="MacChart"/>.
    /// </summary>
    /// <param name="chart">Target chart to configure.</param>
    /// <param name="enabled"><see langword="true"/> to enable wheel zoom and drag panning; otherwise <see langword="false"/>.</param>
    /// <returns>The configured <paramref name="chart"/> instance for fluent chaining.</returns>
    public static MacChart WithZoomAndPan(this MacChart chart, bool enabled = true)
    {
        if (chart is null)
            throw new ArgumentNullException(nameof(chart));
        chart.AllowZoomAndPan = enabled;
        return chart;
    }

    /// <summary>
    /// Configures the domain bounds (<see cref="MacChart.GaugeMin"/>, <see cref="MacChart.GaugeMax"/>),
    /// optional target marker (<see cref="MacChart.GaugeTarget"/>), and optional unit label (<see cref="MacChart.GaugeUnit"/>)
    /// for a <see cref="MacChartType.Gauge"/> chart.
    /// </summary>
    /// <param name="chart">Target chart to configure.</param>
    /// <param name="min">Minimum gauge domain value.</param>
    /// <param name="max">Maximum gauge domain value.</param>
    /// <param name="target">Optional target reference tick value along the gauge arc.</param>
    /// <param name="unit">Optional unit label rendered beneath the gauge readout (for example <c>"%"</c> or <c>"ms"</c>).</param>
    /// <returns>The configured <paramref name="chart"/> instance for fluent chaining.</returns>
    public static MacChart WithGaugeRange(
        this MacChart chart,
        double min,
        double max,
        double? target = null,
        string? unit = null)
    {
        if (chart is null)
            throw new ArgumentNullException(nameof(chart));
        chart.GaugeMin = min;
        chart.GaugeMax = max;
        chart.GaugeTarget = target;
        chart.GaugeUnit = unit;
        return chart;
    }

    /// <summary>
    /// Configures the trailing password reveal toggle button (<see cref="MacTextField.ShowPasswordRevealButton"/>)
    /// and automatic re-masking on focus loss (<see cref="MacTextField.HidePasswordOnBlur"/>) on a <see cref="MacTextField"/>.
    /// </summary>
    /// <param name="textField">Target text field to configure.</param>
    /// <param name="show"><see langword="true"/> to show the trailing reveal toggle when <see cref="MacTextField.IsPassword"/> is enabled; otherwise <see langword="false"/>.</param>
    /// <param name="hideOnBlur"><see langword="true"/> to automatically re-mask revealed text when focus is lost; otherwise <see langword="false"/>.</param>
    /// <returns>The configured <paramref name="textField"/> instance for fluent chaining.</returns>
    public static MacTextField WithPasswordReveal(
        this MacTextField textField,
        bool show = true,
        bool hideOnBlur = true)
    {
        if (textField is null)
            throw new ArgumentNullException(nameof(textField));
        textField.ShowPasswordRevealButton = show;
        textField.HidePasswordOnBlur = hideOnBlur;
        return textField;
    }

    /// <summary>
    /// Enables or disables the built-in trailing clear (<c>×</c>) button (<see cref="MacTextField.ShowClearButton"/>)
    /// on a <see cref="MacTextField"/>.
    /// </summary>
    /// <param name="textField">Target text field to configure.</param>
    /// <param name="show"><see langword="true"/> to display the clear button when text is non-empty; otherwise <see langword="false"/>.</param>
    /// <returns>The configured <paramref name="textField"/> instance for fluent chaining.</returns>
    public static MacTextField WithClearButton(this MacTextField textField, bool show = true)
    {
        if (textField is null)
            throw new ArgumentNullException(nameof(textField));
        textField.ShowClearButton = show;
        return textField;
    }

    /// <summary>
    /// Sets the maximum allowed character length (<see cref="MacTextField.MaxLength"/>) on a <see cref="MacTextField"/>.
    /// </summary>
    /// <param name="textField">Target text field to configure.</param>
    /// <param name="maxLength">Maximum character count, or <c>0</c> for unlimited length.</param>
    /// <returns>The configured <paramref name="textField"/> instance for fluent chaining.</returns>
    public static MacTextField WithMaxLength(this MacTextField textField, int maxLength)
    {
        if (textField is null)
            throw new ArgumentNullException(nameof(textField));
        textField.MaxLength = maxLength;
        return textField;
    }

    /// <summary>
    /// Enables or disables soft word-wrapping (<see cref="MacCodeEditor.WordWrap"/>) on a <see cref="MacCodeEditor"/>.
    /// </summary>
    /// <param name="editor">Target code editor to configure.</param>
    /// <param name="wordWrap"><see langword="true"/> to wrap long source lines to the viewport; <see langword="false"/> for horizontal scrolling.</param>
    /// <returns>The configured <paramref name="editor"/> instance for fluent chaining.</returns>
    public static MacCodeEditor WithWordWrap(this MacCodeEditor editor, bool wordWrap = true)
    {
        if (editor is null)
            throw new ArgumentNullException(nameof(editor));
        editor.WordWrap = wordWrap;
        return editor;
    }

    /// <summary>
    /// Sets the number of space columns per tab stop (<see cref="MacCodeEditor.TabSize"/>) on a <see cref="MacCodeEditor"/>.
    /// </summary>
    /// <param name="editor">Target code editor to configure.</param>
    /// <param name="tabSize">Tab stop column width (clamped to <c>[1, 16]</c>).</param>
    /// <returns>The configured <paramref name="editor"/> instance for fluent chaining.</returns>
    public static MacCodeEditor WithTabSize(this MacCodeEditor editor, int tabSize)
    {
        if (editor is null)
            throw new ArgumentNullException(nameof(editor));
        editor.TabSize = tabSize;
        return editor;
    }

    /// <summary>
    /// Enables or disables soft word-wrapping (<see cref="MacTextArea.WordWrap"/>) on a <see cref="MacTextArea"/>.
    /// </summary>
    /// <param name="textArea">Target multi-line text area to configure.</param>
    /// <param name="wordWrap"><see langword="true"/> to wrap long lines to the viewport; <see langword="false"/> for horizontal scrolling.</param>
    /// <returns>The configured <paramref name="textArea"/> instance for fluent chaining.</returns>
    public static MacTextArea WithWordWrap(this MacTextArea textArea, bool wordWrap = true)
    {
        if (textArea is null)
            throw new ArgumentNullException(nameof(textArea));
        textArea.WordWrap = wordWrap;
        return textArea;
    }

    /// <summary>
    /// Sets the number of space columns per tab stop (<see cref="MacTextArea.TabSize"/>) on a <see cref="MacTextArea"/>.
    /// </summary>
    /// <param name="textArea">Target multi-line text area to configure.</param>
    /// <param name="tabSize">Tab stop column width (clamped to <c>[1, 16]</c>).</param>
    /// <returns>The configured <paramref name="textArea"/> instance for fluent chaining.</returns>
    public static MacTextArea WithTabSize(this MacTextArea textArea, int tabSize)
    {
        if (textArea is null)
            throw new ArgumentNullException(nameof(textArea));
        textArea.TabSize = tabSize;
        return textArea;
    }

    /// <summary>
    /// Configures the form layout direction (<see cref="MacForm.LayoutMode"/>), horizontal label column width
    /// (<see cref="MacForm.LabelWidth"/>), and horizontal label-to-input gap (<see cref="MacForm.LabelGap"/>)
    /// on a <see cref="MacForm"/>.
    /// </summary>
    /// <param name="form">Target form to configure.</param>
    /// <param name="mode">Form layout mode (<see cref="MacFormLayoutMode.Vertical"/> or <see cref="MacFormLayoutMode.Horizontal"/>).</param>
    /// <param name="labelWidth">Label column width in DIPs when in horizontal mode (defaults to <c>120</c>).</param>
    /// <param name="labelGap">Gap in DIPs between the label column and input column in horizontal mode (defaults to <c>12</c>).</param>
    /// <returns>The configured <paramref name="form"/> instance for fluent chaining.</returns>
    public static MacForm WithFormLayout(
        this MacForm form,
        MacFormLayoutMode mode,
        float labelWidth = 120f,
        float labelGap = 12f)
    {
        if (form is null)
            throw new ArgumentNullException(nameof(form));
        form.LayoutMode = mode;
        form.LabelWidth = labelWidth;
        form.LabelGap = labelGap;
        return form;
    }

    /// <summary>
    /// Enables or disables automatic form submission when pressing <see cref="MacKey.Enter"/> inside single-line
    /// descendant inputs (<see cref="MacForm.SubmitOnEnter"/>).
    /// </summary>
    /// <param name="form">Target form to configure.</param>
    /// <param name="submitOnEnter"><see langword="true"/> to submit on Enter; otherwise <see langword="false"/>.</param>
    /// <returns>The configured <paramref name="form"/> instance for fluent chaining.</returns>
    public static MacForm WithSubmitOnEnter(this MacForm form, bool submitOnEnter = true)
    {
        if (form is null)
            throw new ArgumentNullException(nameof(form));
        form.SubmitOnEnter = submitOnEnter;
        return form;
    }

    /// <summary>
    /// Enables and attaches the built-in DevTools inspector overlay on <paramref name="root"/> via
    /// <see cref="MacWindowRoot.EnableDevTools"/>.
    /// </summary>
    /// <param name="root">Target window root to configure.</param>
    /// <param name="toggleKey">Keyboard key that toggles the DevTools overlay (defaults to <see cref="MacKey.F12"/>).</param>
    /// <param name="configure">Optional callback to customize <see cref="MacDevToolsOptions"/> before attaching.</param>
    /// <returns>The configured <paramref name="root"/> instance for fluent chaining.</returns>
    public static MacWindowRoot WithDevTools(
        this MacWindowRoot root,
        MacKey toggleKey = MacKey.F12,
        Action<MacDevToolsOptions>? configure = null)
    {
        if (root is null)
            throw new ArgumentNullException(nameof(root));
        root.EnableDevTools(toggleKey, configure);
        return root;
    }

    /// <summary>
    /// Applies a custom OKLCH brand-accent <see cref="MacTheme"/> created via <see cref="MacTheme.CreateCustom"/>
    /// to <see cref="MacWindowRoot.Theme"/>.
    /// </summary>
    /// <param name="root">Target window root to configure.</param>
    /// <param name="brandAccent">Brand seed color used to derive hover, pressed, selection, focus ring, and WCAG-AA foreground tokens.</param>
    /// <param name="mode">Appearance brightness mode (defaults to <see cref="MacThemeMode.Light"/>).</param>
    /// <param name="style">Visual aesthetic generation (defaults to <see cref="MacVisualStyle.LiquidGlass"/>).</param>
    /// <returns>The configured <paramref name="root"/> instance for fluent chaining.</returns>
    public static MacWindowRoot WithCustomTheme(
        this MacWindowRoot root,
        MacColor brandAccent,
        MacThemeMode mode = MacThemeMode.Light,
        MacVisualStyle style = MacVisualStyle.LiquidGlass)
    {
        if (root is null)
            throw new ArgumentNullException(nameof(root));
        root.Theme = MacTheme.CreateCustom(mode, style, brandAccent);
        return root;
    }
}

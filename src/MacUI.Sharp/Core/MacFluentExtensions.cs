using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Core;

/// <summary>
/// AntdUI-inspired fluent builder extensions for configuring <see cref="MacElement"/> instances inline.
/// </summary>
public static class MacFluentExtensions
{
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
    /// Sets sibling render and hit-test stacking order (<see cref="MacElement.ZIndex"/>).
    /// </summary>
    public static T WithZIndex<T>(this T element, int zIndex) where T : MacElement
    {
        if (element is null)
            throw new ArgumentNullException(nameof(element));
        element.ZIndex = zIndex;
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
}

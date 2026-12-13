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
}

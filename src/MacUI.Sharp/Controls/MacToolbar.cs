using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Horizontal Apple macOS toolbar supporting action controls, flexible spacers, and vertical hairline dividers.
/// Empty areas pass hit-testing through so unified titlebars remain draggable.
/// </summary>
public class MacToolbar : MacElement
{
    private sealed class ToolbarSpacer : MacElement
    {
        public ToolbarSpacer()
        {
            IsHitTestVisible = false;
        }

        protected override MacSize MeasureOverride(MacSize availableSize) => new(8f, 1f);
    }

    private sealed class ToolbarDivider : MacElement
    {
        public ToolbarDivider()
        {
            Width = 9f;
            Height = 18f;
            IsHitTestVisible = false;
        }

        protected override MacSize MeasureOverride(MacSize availableSize) => new(9f, 18f);

        protected override void OnRender(IMacCanvas canvas)
        {
            MacTheme theme = EffectiveTheme;
            float cx = Bounds.CenterX;
            canvas.DrawLine(
                new MacPoint(cx, Bounds.Top + 1f),
                new MacPoint(cx, Bounds.Bottom - 1f),
                ApplyElementOpacity(theme.SeparatorColor),
                1f,
                roundCap: true);
        }
    }

    private float _spacing = 6f;

    public MacToolbar()
    {
        Height = 32f;
        IsFocusable = true;
    }

    public float Spacing
    {
        get => _spacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (Math.Abs(_spacing - clamped) < 0.001f) return;
            _spacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacToolbar AddItem(MacElement item)
    {
        AddChild(item);
        return this;
    }

    public MacToolbar AddSpacer()
    {
        AddChild(new ToolbarSpacer());
        return this;
    }

    public MacToolbar AddDivider()
    {
        AddChild(new ToolbarDivider());
        return this;
    }

    protected override bool HitTestSelf(MacPoint point) => false;

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled)
            return;

        if (e.Key != MacKey.Left && e.Key != MacKey.Right && e.Key != MacKey.Home && e.Key != MacKey.End)
            return;

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        MacElement? currentFocused = root?.FocusManager.FocusedElement;
        if (currentFocused != null && currentFocused.IsAcceptingTextInput)
            return;

        var focusables = new List<MacElement>(Children.Count);
        CollectFocusableToolbarItems(this, focusables);
        if (focusables.Count == 0)
            return;

        if (currentFocused == null)
        {
            for (int i = 0; i < focusables.Count; i++)
            {
                if (focusables[i].IsFocused)
                {
                    currentFocused = focusables[i];
                    break;
                }
            }
        }

        if (currentFocused != null && currentFocused.IsAcceptingTextInput)
            return;

        int currentIndex = currentFocused != null ? focusables.IndexOf(currentFocused) : -1;
        int targetIndex = e.Key switch
        {
            MacKey.Right => currentIndex < 0 ? 0 : (currentIndex + 1) % focusables.Count,
            MacKey.Left => currentIndex < 0 ? focusables.Count - 1 : (currentIndex - 1 + focusables.Count) % focusables.Count,
            MacKey.Home => 0,
            MacKey.End => focusables.Count - 1,
            _ => -1
        };

        if (targetIndex < 0)
            return;

        MacElement target = focusables[targetIndex];
        if (root != null)
        {
            root.FocusManager.SetFocus(target, fromPointer: false);
        }
        else
        {
            if (currentFocused != null && !ReferenceEquals(currentFocused, target))
            {
                currentFocused.IsFocused = false;
                currentFocused.IsFocusVisible = false;
                currentFocused.OnFocusChanged(false);
                currentFocused.InvalidateVisual();
            }

            if (!target.IsFocused)
            {
                target.IsFocused = true;
                target.IsFocusVisible = true;
                target.OnFocusChanged(true);
                target.InvalidateVisual();
            }
        }

        e.Handled = true;
    }

    private static void CollectFocusableToolbarItems(MacElement container, List<MacElement> target)
    {
        IReadOnlyList<MacElement> children = container.Children;
        for (int i = 0; i < children.Count; i++)
        {
            MacElement child = children[i];
            if (!child.IsVisible || !child.IsEnabled)
                continue;

            if (child is ToolbarSpacer || child is ToolbarDivider)
                continue;

            if (child.IsFocusable)
            {
                target.Add(child);
            }
            else if (child.Children.Count > 0)
            {
                CollectFocusableToolbarItems(child, target);
            }
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        float totalW = 0f;
        float maxH = 0f;
        int visibleCount = 0;

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            MacSize measured = child.Measure(new MacSize(float.PositiveInfinity, inner.Height));
            if (visibleCount > 0)
                totalW += _spacing;

            totalW += measured.Width;
            if (measured.Height > maxH) maxH = measured.Height;
            visibleCount++;
        }

        float desiredW = totalW + Padding.Horizontal;
        float desiredH = Math.Max(28f, maxH + Padding.Vertical);
        return new MacSize(desiredW, desiredH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float fixedWidth = 0f;
        int spacerCount = 0;
        int visibleCount = 0;

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            if (visibleCount > 0)
                fixedWidth += _spacing;

            if (child is ToolbarSpacer)
                spacerCount++;
            else
                fixedWidth += child.DesiredSize.Width;

            visibleCount++;
        }

        float extraSpace = Math.Max(0f, inner.Width - fixedWidth);
        float spacerW = spacerCount > 0 ? extraSpace / spacerCount : 0f;

        float x = inner.X;
        int placed = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;

            if (placed > 0)
                x += _spacing;

            if (child is ToolbarSpacer)
            {
                child.Arrange(new MacRect(x, inner.Y, spacerW, inner.Height));
                x += spacerW;
            }
            else
            {
                float cw = child.DesiredSize.Width;
                float ch = Math.Min(inner.Height, child.DesiredSize.Height);
                float cy = inner.Y + (inner.Height - ch) * 0.5f;
                child.Arrange(new MacRect(x, cy, cw, ch));
                x += cw;
            }

            placed++;
        }
    }
}

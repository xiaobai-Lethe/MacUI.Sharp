using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Layout;

public enum MacDock
{
    Left = 0,
    Top = 1,
    Right = 2,
    Bottom = 3
}

/// <summary>
/// Arranges child elements docked to the edges of the container, optionally filling the remaining area with the last child.
/// </summary>
public class MacDockPanel : MacElement
{
    private readonly Dictionary<MacElement, MacDock> _docks = new();
    private bool _lastChildFill = true;

    public bool LastChildFill
    {
        get => _lastChildFill;
        set
        {
            if (_lastChildFill == value) return;
            _lastChildFill = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacDockPanel Add(MacElement child, MacDock dock = MacDock.Left)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));

        _docks[child] = dock;
        AddChild(child);
        return this;
    }

    public void SetDock(MacElement child, MacDock dock)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));

        _docks[child] = dock;
        InvalidateMeasure();
        InvalidateVisual();
    }

    public MacDock GetDock(MacElement child) =>
        _docks.TryGetValue(child, out MacDock dock) ? dock : MacDock.Left;

    protected override void OnChildRemoved(MacElement child)
    {
        _docks.Remove(child);
    }

    protected override void OnChildrenCleared()
    {
        _docks.Clear();
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        float usedW = 0f;
        float usedH = 0f;
        float maxW = 0f;
        float maxH = 0f;

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            float remW = float.IsInfinity(inner.Width) ? float.PositiveInfinity : Math.Max(0f, inner.Width - usedW);
            float remH = float.IsInfinity(inner.Height) ? float.PositiveInfinity : Math.Max(0f, inner.Height - usedH);

            MacSize measured = child.Measure(new MacSize(remW, remH));
            MacDock dock = GetDock(child);

            switch (dock)
            {
                case MacDock.Left:
                case MacDock.Right:
                    maxH = Math.Max(maxH, usedH + measured.Height);
                    usedW += measured.Width;
                    break;
                case MacDock.Top:
                case MacDock.Bottom:
                    maxW = Math.Max(maxW, usedW + measured.Width);
                    usedH += measured.Height;
                    break;
            }
        }

        maxW = Math.Max(maxW, usedW);
        maxH = Math.Max(maxH, usedH);
        return new MacSize(maxW + Padding.Horizontal, maxH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float left = inner.Left;
        float top = inner.Top;
        float right = inner.Right;
        float bottom = inner.Bottom;

        int lastVisibleIndex = -1;
        for (int i = Children.Count - 1; i >= 0; i--)
        {
            if (Children[i].IsVisible)
            {
                lastVisibleIndex = i;
                break;
            }
        }

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            float remW = Math.Max(0f, right - left);
            float remH = Math.Max(0f, bottom - top);

            if (LastChildFill && i == lastVisibleIndex)
            {
                child.Arrange(new MacRect(left, top, remW, remH));
                break;
            }

            MacDock dock = GetDock(child);
            switch (dock)
            {
                case MacDock.Left:
                {
                    float w = Math.Min(remW, child.DesiredSize.Width);
                    child.Arrange(new MacRect(left, top, w, remH));
                    left += w;
                    break;
                }
                case MacDock.Right:
                {
                    float w = Math.Min(remW, child.DesiredSize.Width);
                    child.Arrange(new MacRect(right - w, top, w, remH));
                    right -= w;
                    break;
                }
                case MacDock.Top:
                {
                    float h = Math.Min(remH, child.DesiredSize.Height);
                    child.Arrange(new MacRect(left, top, remW, h));
                    top += h;
                    break;
                }
                case MacDock.Bottom:
                {
                    float h = Math.Min(remH, child.DesiredSize.Height);
                    child.Arrange(new MacRect(left, bottom - h, remW, h));
                    bottom -= h;
                    break;
                }
            }
        }
    }
}

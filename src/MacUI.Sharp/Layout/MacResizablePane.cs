using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Layout;

/// <summary>
/// macOS split-view container with a draggable vertical divider between <see cref="SidePane"/> and <see cref="MainContent"/>.
/// </summary>
public class MacResizablePane : MacElement
{
    private MacElement? _sidePane;
    private MacElement? _mainContent;
    private float _paneWidth = 240f;
    private float _minPaneWidth = 180f;
    private float _maxPaneWidth = 420f;
    private float _dividerHitWidth = 8f;

    private bool _isDragging;
    private bool _isSplitterHovered;
    private float _dragStartX;
    private float _dragStartPaneWidth;

    public event Action<float>? PaneWidthChanged;

    public MacElement? SidePane
    {
        get => _sidePane;
        set
        {
            if (ReferenceEquals(_sidePane, value)) return;
            if (_sidePane != null) RemoveChild(_sidePane);
            _sidePane = value;
            if (_sidePane != null) InsertChild(0, _sidePane);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacElement? MainContent
    {
        get => _mainContent;
        set
        {
            if (ReferenceEquals(_mainContent, value)) return;
            if (_mainContent != null) RemoveChild(_mainContent);
            _mainContent = value;
            if (_mainContent != null) AddChild(_mainContent);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float PaneWidth
    {
        get => _paneWidth;
        set
        {
            float clamped = MathHelper.Clamp(value, _minPaneWidth, _maxPaneWidth);
            if (MathHelper.Approximately(_paneWidth, clamped))
                return;

            _paneWidth = clamped;
            if (!Bounds.IsEmpty)
            {
                Measure(Bounds.Size);
                ArrangeOverride(Bounds);
            }
            InvalidateMeasure();
            InvalidateVisual();
            PaneWidthChanged?.Invoke(_paneWidth);
        }
    }

    public float MinPaneWidth
    {
        get => _minPaneWidth;
        set
        {
            _minPaneWidth = Math.Max(48f, value);
            if (_maxPaneWidth < _minPaneWidth)
                _maxPaneWidth = _minPaneWidth;
            PaneWidth = _paneWidth;
        }
    }

    public float MaxPaneWidth
    {
        get => _maxPaneWidth;
        set
        {
            _maxPaneWidth = Math.Max(_minPaneWidth, value);
            PaneWidth = _paneWidth;
        }
    }

    public float DividerHitWidth
    {
        get => _dividerHitWidth;
        set => _dividerHitWidth = Math.Max(4f, value);
    }

    private float ResolveEffectivePaneWidth(float totalWidth)
    {
        if (_sidePane == null || !_sidePane.IsVisible)
            return 0f;

        float maxAllowed = Math.Max(_minPaneWidth, Math.Min(_maxPaneWidth, totalWidth - 120f));
        return MathHelper.Clamp(_paneWidth, Math.Min(_minPaneWidth, totalWidth), maxAllowed);
    }

    public bool IsPointInSplitter(MacPoint point)
    {
        if (_sidePane == null || !_sidePane.IsVisible || Bounds.IsEmpty)
            return false;

        float dividerX = Bounds.X + Padding.Left + ResolveEffectivePaneWidth(Bounds.Width - Padding.Horizontal);
        return Math.Abs(point.X - dividerX) <= DividerHitWidth * 0.5f &&
               point.Y >= Bounds.Top &&
               point.Y <= Bounds.Bottom;
    }

    public override MacElement? HitTest(MacPoint point)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(point))
            return null;

        if (_isDragging || IsPointInSplitter(point))
        {
            Cursor = MacCursorType.ResizeHorizontal;
            return this;
        }

        Cursor = MacCursorType.Arrow;
        return base.HitTest(point);
    }

    public override void OnPointerEntered(MacPointerEventArgs e)
    {
        UpdateSplitterHover(e.Position);
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (!_isDragging && _isSplitterHovered)
        {
            _isSplitterHovered = false;
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (_isDragging)
        {
            float delta = e.Position.X - _dragStartX;
            float maxForBounds = Bounds.Width > 140f
                ? Math.Min(MaxPaneWidth, Bounds.Width - 120f)
                : MaxPaneWidth;
            float target = MathHelper.Clamp(_dragStartPaneWidth + delta, MinPaneWidth, Math.Max(MinPaneWidth, maxForBounds));
            PaneWidth = target;
            Cursor = MacCursorType.ResizeHorizontal;
            e.Handled = true;
            return;
        }

        UpdateSplitterHover(e.Position);
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (IsPointInSplitter(e.Position))
        {
            _isDragging = true;
            _isSplitterHovered = true;
            _dragStartX = e.Position.X;
            _dragStartPaneWidth = PaneWidth;
            Cursor = MacCursorType.ResizeHorizontal;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isDragging)
        {
            _isDragging = false;
            UpdateSplitterHover(e.Position);
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = _isDragging || _isSplitterHovered;
        _isDragging = false;
        _isSplitterHovered = false;
        _dragStartX = 0f;
        _dragStartPaneWidth = 0f;
        Cursor = MacCursorType.Arrow;
        if (changed)
            InvalidateVisual();
    }

    private void UpdateSplitterHover(MacPoint position)
    {
        bool over = IsPointInSplitter(position);
        Cursor = over || _isDragging ? MacCursorType.ResizeHorizontal : MacCursorType.Arrow;
        if (_isSplitterHovered != over)
        {
            _isSplitterHovered = over;
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        bool hasSide = _sidePane != null && _sidePane.IsVisible;
        float sideW = hasSide
            ? (float.IsInfinity(inner.Width) ? _paneWidth : ResolveEffectivePaneWidth(inner.Width))
            : 0f;

        float maxH = 0f;
        if (hasSide)
        {
            MacSize s = _sidePane!.Measure(new MacSize(sideW, inner.Height));
            if (s.Height > maxH) maxH = s.Height;
        }

        float mainW = 0f;
        if (_mainContent != null && _mainContent.IsVisible)
        {
            float remW = float.IsInfinity(inner.Width)
                ? float.PositiveInfinity
                : Math.Max(0f, inner.Width - sideW - (hasSide ? 1f : 0f));
            MacSize m = _mainContent.Measure(new MacSize(remW, inner.Height));
            mainW = m.Width;
            if (m.Height > maxH) maxH = m.Height;
        }

        float totalW = float.IsInfinity(inner.Width)
            ? sideW + mainW + (hasSide ? 1f : 0f)
            : inner.Width;

        return new MacSize(totalW + Padding.Horizontal, maxH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        bool hasSide = _sidePane != null && _sidePane.IsVisible;
        float sideW = hasSide ? ResolveEffectivePaneWidth(inner.Width) : 0f;

        if (hasSide)
        {
            _sidePane!.Arrange(new MacRect(inner.X, inner.Y, sideW, inner.Height));
        }

        if (_mainContent != null && _mainContent.IsVisible)
        {
            float mainX = inner.X + sideW + (hasSide ? 1f : 0f);
            float mainW = Math.Max(0f, inner.Right - mainX);
            _mainContent.Arrange(new MacRect(mainX, inner.Y, mainW, inner.Height));
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        base.RenderChildren(canvas);

        if (_sidePane == null || !_sidePane.IsVisible)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        float dividerX = inner.X + ResolveEffectivePaneWidth(inner.Width) + 0.5f;

        MacColor lineColor = _isDragging
            ? theme.AccentColor.WithOpacity(0.75)
            : _isSplitterHovered
                ? theme.BorderHigh
                : theme.SeparatorColor;

        float thickness = _isDragging ? 2f : 1f;
        canvas.DrawLine(
            new MacPoint(dividerX, inner.Top),
            new MacPoint(dividerX, inner.Bottom),
            ApplyElementOpacity(lineColor),
            thickness,
            roundCap: false);
    }
}

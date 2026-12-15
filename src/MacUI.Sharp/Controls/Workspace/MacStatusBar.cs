using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Horizontal alignment zone inside a <see cref="MacStatusBar"/>.
/// </summary>
public enum MacStatusBarAlignment
{
    Left = 0,
    Center = 1,
    Right = 2
}

/// <summary>
/// Declarative item displayed inside a <see cref="MacStatusBar"/> zone with optional icon,
/// live semantic status indicator dot, tooltip text, and click callback.
/// </summary>
public sealed class MacStatusBarItem
{
    public MacStatusBarItem()
    {
    }

    public MacStatusBarItem(
        string id,
        string text,
        MacStatusBarAlignment alignment = MacStatusBarAlignment.Left,
        MacIconGlyph icon = MacIconGlyph.None,
        MacColor? statusDotColor = null,
        string? tooltip = null,
        bool isClickable = false,
        Action? onClick = null)
    {
        Id = id ?? string.Empty;
        Text = text ?? string.Empty;
        Alignment = alignment;
        Icon = icon;
        StatusDotColor = statusDotColor;
        Tooltip = tooltip;
        IsClickable = isClickable || onClick != null;
        OnClick = onClick;
    }

    public string Id { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    public MacIconGlyph Icon { get; set; } = MacIconGlyph.None;

    public MacColor? StatusDotColor { get; set; }

    public string? Tooltip { get; set; }

    public bool IsClickable { get; set; }

    public Action? OnClick { get; set; }

    public MacStatusBarAlignment Alignment { get; set; } = MacStatusBarAlignment.Left;

    public bool IsVisible { get; set; } = true;

    internal bool EffectivelyClickable => IsClickable || OnClick != null;
}

/// <summary>
/// Authentic Apple macOS Xcode / Finder bottom status bar (26–28px height) featuring a crisp 1px top hairline
/// separator, subtle frosted/chrome surface fill, three logical zones (<see cref="LeftItems"/>,
/// <see cref="CenterItems"/>, <see cref="RightItems"/>) with optional child <see cref="MacElement"/> slots,
/// a compact built-in zoom slider/percentage control, and an animated activity progress badge.
/// </summary>
public class MacStatusBar : MacElement
{
    private const float HorizontalPadding = 10f;
    private const float ItemGap = 6f;
    private const float ItemPillPadX = 6f;
    private const float ZoomMinusWidth = 16f;
    private const float ZoomTrackWidth = 64f;
    private const float ZoomPlusWidth = 16f;
    private const float ZoomLabelWidth = 38f;
    private const float ZoomTotalWidth = ZoomMinusWidth + 4f + ZoomTrackWidth + 4f + ZoomPlusWidth + 4f + ZoomLabelWidth;

    private readonly struct ItemHitBox
    {
        public ItemHitBox(MacStatusBarItem item, MacRect rect)
        {
            Item = item;
            Rect = rect;
        }

        public MacStatusBarItem Item { get; }
        public MacRect Rect { get; }
    }

    private readonly List<MacStatusBarItem> _items = new();
    private readonly List<ItemHitBox> _itemHitBoxes = new();

    private MacElement? _leftSlot;
    private MacElement? _centerSlot;
    private MacElement? _rightSlot;

    private bool _showZoomControl;
    private int _minZoomPercent = 25;
    private int _maxZoomPercent = 400;
    private int _zoomPercent = 100;
    private int _zoomStep = 25;

    private bool _isBusy;
    private string? _activityText;
    private double _spinnerElapsed;
    private int _lastSpinnerStep = -1;

    // Computed interactive rectangles
    private MacRect _activityRect = MacRect.Empty;
    private MacRect _zoomMinusRect = MacRect.Empty;
    private MacRect _zoomTrackRect = MacRect.Empty;
    private MacRect _zoomPlusRect = MacRect.Empty;
    private MacRect _zoomLabelRect = MacRect.Empty;
    private MacRect _centerClipRect = MacRect.Empty;

    // Interactive state
    private string? _hoveredItemId;
    private string? _pressedItemId;
    private int _focusedClickableIndex = -1;
    private bool _isDraggingZoom;
    private bool _zoomMinusHovered;
    private bool _zoomPlusHovered;
    private bool _zoomLabelHovered;

    /// <summary>
    /// Raised when a clickable <see cref="MacStatusBarItem"/> is clicked or activated via keyboard.
    /// </summary>
    public event Action<MacStatusBarItem>? ItemClicked;

    /// <summary>
    /// Raised whenever <see cref="ZoomPercent"/> changes.
    /// </summary>
    public event Action<int>? ZoomChanged;

    public MacStatusBar()
    {
        IsFocusable = true;
        Cursor = MacCursorType.Arrow;
    }

    public IReadOnlyList<MacStatusBarItem> Items => _items;

    public IReadOnlyList<MacStatusBarItem> LeftItems => FilterByAlignment(MacStatusBarAlignment.Left);

    public IReadOnlyList<MacStatusBarItem> CenterItems => FilterByAlignment(MacStatusBarAlignment.Center);

    public IReadOnlyList<MacStatusBarItem> RightItems => FilterByAlignment(MacStatusBarAlignment.Right);

    public MacStatusBarItem? HoveredItem
    {
        get
        {
            if (string.IsNullOrEmpty(_hoveredItemId))
                return null;
            return FindItem(_hoveredItemId!);
        }
    }

    public MacElement? LeftSlot
    {
        get => _leftSlot;
        set
        {
            if (ReferenceEquals(_leftSlot, value)) return;
            if (_leftSlot != null) RemoveChild(_leftSlot);
            _leftSlot = value;
            if (_leftSlot != null) AddChild(_leftSlot);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacElement? CenterSlot
    {
        get => _centerSlot;
        set
        {
            if (ReferenceEquals(_centerSlot, value)) return;
            if (_centerSlot != null) RemoveChild(_centerSlot);
            _centerSlot = value;
            if (_centerSlot != null) AddChild(_centerSlot);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacElement? RightSlot
    {
        get => _rightSlot;
        set
        {
            if (ReferenceEquals(_rightSlot, value)) return;
            if (_rightSlot != null) RemoveChild(_rightSlot);
            _rightSlot = value;
            if (_rightSlot != null) AddChild(_rightSlot);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool ShowZoomControl
    {
        get => _showZoomControl;
        set
        {
            if (_showZoomControl == value) return;
            _showZoomControl = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public int MinZoomPercent
    {
        get => _minZoomPercent;
        set
        {
            _minZoomPercent = Math.Max(10, value);
            if (_maxZoomPercent < _minZoomPercent)
                _maxZoomPercent = _minZoomPercent;
            ZoomPercent = _zoomPercent;
        }
    }

    public int MaxZoomPercent
    {
        get => _maxZoomPercent;
        set
        {
            _maxZoomPercent = Math.Max(_minZoomPercent, value);
            ZoomPercent = _zoomPercent;
        }
    }

    public int ZoomStep
    {
        get => _zoomStep;
        set => _zoomStep = Math.Max(1, value);
    }

    public int ZoomPercent
    {
        get => _zoomPercent;
        set
        {
            int clamped = MathHelper.Clamp(value, _minZoomPercent, _maxZoomPercent);
            if (_zoomPercent == clamped)
                return;
            _zoomPercent = clamped;
            InvalidateVisual();
            ZoomChanged?.Invoke(_zoomPercent);
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (_isBusy == value) return;
            _isBusy = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string? ActivityText
    {
        get => _activityText;
        set
        {
            if (string.Equals(_activityText, value, StringComparison.Ordinal))
                return;
            _activityText = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacStatusBar AddItem(MacStatusBarItem item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));
        _items.Add(item);
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacStatusBar AddLeftItem(
        string id,
        string text,
        MacIconGlyph icon = MacIconGlyph.None,
        MacColor? statusDotColor = null,
        Action? onClick = null,
        string? tooltip = null,
        bool? isClickable = null) =>
        AddItem(new MacStatusBarItem(id, text, MacStatusBarAlignment.Left, icon, statusDotColor, tooltip, isClickable ?? (onClick != null), onClick));

    public MacStatusBar AddCenterItem(
        string id,
        string text,
        MacIconGlyph icon = MacIconGlyph.None,
        MacColor? statusDotColor = null,
        Action? onClick = null,
        string? tooltip = null,
        bool? isClickable = null) =>
        AddItem(new MacStatusBarItem(id, text, MacStatusBarAlignment.Center, icon, statusDotColor, tooltip, isClickable ?? (onClick != null), onClick));

    public MacStatusBar AddRightItem(
        string id,
        string text,
        MacIconGlyph icon = MacIconGlyph.None,
        MacColor? statusDotColor = null,
        Action? onClick = null,
        string? tooltip = null,
        bool? isClickable = null) =>
        AddItem(new MacStatusBarItem(id, text, MacStatusBarAlignment.Right, icon, statusDotColor, tooltip, isClickable ?? (onClick != null), onClick));

    public bool RemoveItem(string id)
    {
        if (string.IsNullOrEmpty(id))
            return false;

        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Id, id, StringComparison.Ordinal))
            {
                _items.RemoveAt(i);
                if (string.Equals(_hoveredItemId, id, StringComparison.Ordinal))
                    _hoveredItemId = null;
                if (string.Equals(_pressedItemId, id, StringComparison.Ordinal))
                    _pressedItemId = null;
                InvalidateMeasure();
                InvalidateVisual();
                return true;
            }
        }
        return false;
    }

    public bool UpdateItemText(string id, string text)
    {
        MacStatusBarItem? item = FindItem(id);
        if (item == null)
            return false;

        string next = text ?? string.Empty;
        if (string.Equals(item.Text, next, StringComparison.Ordinal))
            return true;

        item.Text = next;
        InvalidateMeasure();
        InvalidateVisual();
        return true;
    }

    public void ClearItems()
    {
        _items.Clear();
        _itemHitBoxes.Clear();
        _hoveredItemId = null;
        _pressedItemId = null;
        _focusedClickableIndex = -1;
        InvalidateMeasure();
        InvalidateVisual();
    }

    private MacStatusBarItem? FindItem(string id)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Id, id, StringComparison.Ordinal))
                return _items[i];
        }
        return null;
    }

    private IReadOnlyList<MacStatusBarItem> FilterByAlignment(MacStatusBarAlignment alignment)
    {
        var result = new List<MacStatusBarItem>();
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].IsVisible && _items[i].Alignment == alignment)
                result.Add(_items[i]);
        }
        return result;
    }

    private List<MacStatusBarItem> GetClickableItems()
    {
        var list = new List<MacStatusBarItem>();
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].IsVisible && _items[i].EffectivelyClickable)
                list.Add(_items[i]);
        }
        return list;
    }

    private string ResolveActivityDisplayText()
    {
        if (!string.IsNullOrEmpty(_activityText))
            return _activityText!;
        return _isBusy ? MacLocalization.Current.Pick("正在处理...", "Working...") : string.Empty;
    }

    private float MeasureStatusItemWidth(MacStatusBarItem item, MacTheme theme)
    {
        MacTextStyle style = CreateItemTextStyle(theme, theme.SecondaryLabelColor);
        float w = ItemPillPadX * 2f;
        bool hasPrev = false;

        if (item.StatusDotColor.HasValue)
        {
            w += 6.5f;
            hasPrev = true;
        }

        if (item.Icon != MacIconGlyph.None)
        {
            if (hasPrev) w += 4.5f;
            w += 12f;
            hasPrev = true;
        }

        if (!string.IsNullOrEmpty(item.Text))
        {
            if (hasPrev) w += 5f;
            w += (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(item.Text, style));
        }

        return Math.Max(18f, w);
    }

    private static MacTextStyle CreateItemTextStyle(MacTheme theme, MacColor color) =>
        theme.Typography.GetStyle(
            MacTypographyRole.Subheadline,
            color,
            MacTextAlignment.Start) with
        {
            FontSize = 11.5f,
            Weight = MacFontWeight.Regular,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private void ComputeLayout(MacRect bounds)
    {
        _itemHitBoxes.Clear();
        _activityRect = MacRect.Empty;
        _zoomMinusRect = MacRect.Empty;
        _zoomTrackRect = MacRect.Empty;
        _zoomPlusRect = MacRect.Empty;
        _zoomLabelRect = MacRect.Empty;
        _centerClipRect = MacRect.Empty;

        if (bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect inner = new(
            bounds.X + HorizontalPadding,
            bounds.Y + 1f,
            Math.Max(0f, bounds.Width - HorizontalPadding * 2f),
            Math.Max(0f, bounds.Height - 1f));

        float pillH = Math.Max(16f, Math.Min(20f, inner.Height - 4f));
        float pillY = inner.Y + (inner.Height - pillH) * 0.5f;

        // 1. Left zone (activity badge -> left items -> left slot)
        float leftCursor = inner.Left;

        string actText = ResolveActivityDisplayText();
        if (_isBusy || !string.IsNullOrEmpty(actText))
        {
            MacTextStyle actStyle = CreateItemTextStyle(theme, theme.SecondaryLabelColor);
            float spinnerW = _isBusy ? 12f : 0f;
            float textW = !string.IsNullOrEmpty(actText)
                ? (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(actText, actStyle))
                : 0f;
            float gapW = (_isBusy && textW > 0f) ? 5f : 0f;
            float actW = ItemPillPadX * 2f + spinnerW + gapW + textW;
            _activityRect = new MacRect(leftCursor, pillY, actW, pillH);
            leftCursor = _activityRect.Right + ItemGap;
        }

        IReadOnlyList<MacStatusBarItem> leftItems = FilterByAlignment(MacStatusBarAlignment.Left);
        for (int i = 0; i < leftItems.Count; i++)
        {
            float w = MeasureStatusItemWidth(leftItems[i], theme);
            MacRect rect = new(leftCursor, pillY, w, pillH);
            _itemHitBoxes.Add(new ItemHitBox(leftItems[i], rect));
            leftCursor = rect.Right + ItemGap;
        }

        if (_leftSlot != null && _leftSlot.IsVisible)
        {
            float sw = _leftSlot.DesiredSize.Width;
            float sh = Math.Min(inner.Height - 2f, _leftSlot.DesiredSize.Height);
            _leftSlot.Arrange(new MacRect(leftCursor, inner.Y + (inner.Height - sh) * 0.5f, sw, sh));
            leftCursor += sw + ItemGap;
        }

        // 2. Right zone (right-to-left: zoom control <- right slot <- right items)
        float rightCursor = inner.Right;

        if (_showZoomControl)
        {
            float zLeft = Math.Max(leftCursor, rightCursor - ZoomTotalWidth);
            _zoomMinusRect = new MacRect(zLeft, pillY, ZoomMinusWidth, pillH);
            _zoomTrackRect = new MacRect(_zoomMinusRect.Right + 4f, inner.Y, ZoomTrackWidth, inner.Height);
            _zoomPlusRect = new MacRect(_zoomTrackRect.Right + 4f, pillY, ZoomPlusWidth, pillH);
            _zoomLabelRect = new MacRect(_zoomPlusRect.Right + 4f, pillY, ZoomLabelWidth, pillH);
            rightCursor = zLeft - ItemGap;
        }

        if (_rightSlot != null && _rightSlot.IsVisible)
        {
            float sw = _rightSlot.DesiredSize.Width;
            float sh = Math.Min(inner.Height - 2f, _rightSlot.DesiredSize.Height);
            float sx = Math.Max(leftCursor, rightCursor - sw);
            _rightSlot.Arrange(new MacRect(sx, inner.Y + (inner.Height - sh) * 0.5f, sw, sh));
            rightCursor = sx - ItemGap;
        }

        IReadOnlyList<MacStatusBarItem> rightItems = FilterByAlignment(MacStatusBarAlignment.Right);
        for (int i = rightItems.Count - 1; i >= 0; i--)
        {
            float w = MeasureStatusItemWidth(rightItems[i], theme);
            float rx = rightCursor - w;
            if (rx < leftCursor)
                break;
            MacRect rect = new(rx, pillY, w, pillH);
            _itemHitBoxes.Add(new ItemHitBox(rightItems[i], rect));
            rightCursor = rx - ItemGap;
        }

        // 3. Center zone (centered inside available middle span)
        float availCenterLeft = leftCursor;
        float availCenterRight = Math.Max(availCenterLeft, rightCursor);
        _centerClipRect = new MacRect(availCenterLeft, inner.Y, availCenterRight - availCenterLeft, inner.Height);

        IReadOnlyList<MacStatusBarItem> centerItems = FilterByAlignment(MacStatusBarAlignment.Center);
        bool hasCenterSlot = _centerSlot != null && _centerSlot.IsVisible;
        if (centerItems.Count > 0 || hasCenterSlot)
        {
            float totalCenterW = 0f;
            var centerWidths = new float[centerItems.Count];
            for (int i = 0; i < centerItems.Count; i++)
            {
                if (i > 0) totalCenterW += ItemGap;
                centerWidths[i] = MeasureStatusItemWidth(centerItems[i], theme);
                totalCenterW += centerWidths[i];
            }
            if (hasCenterSlot)
            {
                if (centerItems.Count > 0) totalCenterW += ItemGap;
                totalCenterW += _centerSlot!.DesiredSize.Width;
            }

            float idealStart = bounds.CenterX - totalCenterW * 0.5f;
            float cx = MathHelper.Clamp(idealStart, availCenterLeft, Math.Max(availCenterLeft, availCenterRight - totalCenterW));

            for (int i = 0; i < centerItems.Count; i++)
            {
                MacRect rect = new(cx, pillY, centerWidths[i], pillH);
                _itemHitBoxes.Add(new ItemHitBox(centerItems[i], rect));
                cx = rect.Right + ItemGap;
            }

            if (hasCenterSlot)
            {
                float sw = _centerSlot!.DesiredSize.Width;
                float sh = Math.Min(inner.Height - 2f, _centerSlot.DesiredSize.Height);
                _centerSlot.Arrange(new MacRect(cx, inner.Y + (inner.Height - sh) * 0.5f, sw, sh));
            }
        }
    }

    private MacStatusBarItem? HitTestItem(MacPoint point)
    {
        for (int i = 0; i < _itemHitBoxes.Count; i++)
        {
            if (_itemHitBoxes[i].Rect.Contains(point))
                return _itemHitBoxes[i].Item;
        }
        return null;
    }

    /// <inheritdoc />
    public override string? ResolveTooltipText(MacPoint windowPoint, out string? shortcut)
    {
        if (TryPointFromWindow(windowPoint, out MacPoint localPoint))
        {
            MacStatusBarItem? item = HitTestItem(localPoint);
            if (item != null && !string.IsNullOrWhiteSpace(item.Tooltip))
            {
                shortcut = null;
                return item.Tooltip;
            }
        }

        return base.ResolveTooltipText(windowPoint, out shortcut);
    }

    private void UpdateZoomFromPointerX(float pointerX)
    {
        if (_zoomTrackRect.IsEmpty)
            return;

        const float thumbPad = 5f;
        float trackLeft = _zoomTrackRect.Left + thumbPad;
        float trackSpan = Math.Max(1f, _zoomTrackRect.Width - thumbPad * 2f);
        float ratio = MathHelper.Clamp((pointerX - trackLeft) / trackSpan, 0f, 1f);
        int target = (int)Math.Round(_minZoomPercent + (_maxZoomPercent - _minZoomPercent) * ratio);
        ZoomPercent = target;
    }

    public override bool HasActiveAnimation => (_isBusy && IsVisible) || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        (_isBusy && IsVisible)
            ? ComputePeriodicWakeDelay(_spinnerElapsed, 1.0 / 12.0, minDelaySeconds: 0.01)
            : (double?)null;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_isBusy || !IsVisible || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        _spinnerElapsed += deltaTime;
        int currentStep = (int)Math.Floor(_spinnerElapsed * 12.0) % 12;
        if (currentStep < 0)
            currentStep += 12;

        if (currentStep != _lastSpinnerStep)
        {
            _lastSpinnerStep = currentStep;
            if (!_activityRect.IsEmpty)
                InvalidateVisual(_activityRect.Inflate(4f, 4f));
            else
                InvalidateVisual();
        }
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (_isDraggingZoom)
        {
            UpdateZoomFromPointerX(e.Position.X);
            Cursor = MacCursorType.Hand;
            e.Handled = true;
            return;
        }

        MacStatusBarItem? hit = HitTestItem(e.Position);
        string? nextHoveredId = hit?.Id;
        bool overMinus = _showZoomControl && !_zoomMinusRect.IsEmpty && _zoomMinusRect.Contains(e.Position);
        bool overPlus = _showZoomControl && !_zoomPlusRect.IsEmpty && _zoomPlusRect.Contains(e.Position);
        bool overLabel = _showZoomControl && !_zoomLabelRect.IsEmpty && _zoomLabelRect.Contains(e.Position);
        bool overTrack = _showZoomControl && !_zoomTrackRect.IsEmpty && _zoomTrackRect.Contains(e.Position);

        bool interactive = (hit != null && hit.EffectivelyClickable) || overMinus || overPlus || overLabel || overTrack;
        Cursor = interactive ? MacCursorType.Hand : MacCursorType.Arrow;

        if (!string.Equals(_hoveredItemId, nextHoveredId, StringComparison.Ordinal) ||
            _zoomMinusHovered != overMinus ||
            _zoomPlusHovered != overPlus ||
            _zoomLabelHovered != overLabel)
        {
            _hoveredItemId = nextHoveredId;
            _zoomMinusHovered = overMinus;
            _zoomPlusHovered = overPlus;
            _zoomLabelHovered = overLabel;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_isDraggingZoom)
            return;

        bool changed = _hoveredItemId != null || _zoomMinusHovered || _zoomPlusHovered || _zoomLabelHovered;
        _hoveredItemId = null;
        _zoomMinusHovered = false;
        _zoomPlusHovered = false;
        _zoomLabelHovered = false;
        Cursor = MacCursorType.Arrow;
        if (changed)
            InvalidateVisual();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (_showZoomControl)
        {
            if (!_zoomTrackRect.IsEmpty && _zoomTrackRect.Contains(e.Position))
            {
                _isDraggingZoom = true;
                UpdateZoomFromPointerX(e.Position.X);
                e.Handled = true;
                InvalidateVisual();
                return;
            }

            if (!_zoomMinusRect.IsEmpty && _zoomMinusRect.Contains(e.Position))
            {
                ZoomPercent = _zoomPercent - _zoomStep;
                e.Handled = true;
                return;
            }

            if (!_zoomPlusRect.IsEmpty && _zoomPlusRect.Contains(e.Position))
            {
                ZoomPercent = _zoomPercent + _zoomStep;
                e.Handled = true;
                return;
            }

            if (!_zoomLabelRect.IsEmpty && _zoomLabelRect.Contains(e.Position))
            {
                ZoomPercent = 100;
                e.Handled = true;
                return;
            }
        }

        MacStatusBarItem? hit = HitTestItem(e.Position);
        if (hit != null && hit.EffectivelyClickable)
        {
            _pressedItemId = hit.Id;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isDraggingZoom)
        {
            _isDraggingZoom = false;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (_pressedItemId != null)
        {
            string pressedId = _pressedItemId;
            _pressedItemId = null;
            e.Handled = true;
            InvalidateVisual();

            MacStatusBarItem? hit = HitTestItem(e.Position);
            if (hit != null &&
                hit.EffectivelyClickable &&
                string.Equals(hit.Id, pressedId, StringComparison.Ordinal))
            {
                hit.OnClick?.Invoke();
                ItemClicked?.Invoke(hit);
            }
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = _isDraggingZoom ||
                       _pressedItemId != null ||
                       _hoveredItemId != null ||
                       _zoomMinusHovered ||
                       _zoomPlusHovered ||
                       _zoomLabelHovered;
        _isDraggingZoom = false;
        _pressedItemId = null;
        _hoveredItemId = null;
        _zoomMinusHovered = false;
        _zoomPlusHovered = false;
        _zoomLabelHovered = false;
        Cursor = MacCursorType.Arrow;
        if (changed)
            InvalidateVisual();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (_showZoomControl)
        {
            if (e.Key == MacKey.Equal)
            {
                ZoomPercent = _zoomPercent + _zoomStep;
                e.Handled = true;
                return;
            }
            if (e.Key == MacKey.Minus)
            {
                ZoomPercent = _zoomPercent - _zoomStep;
                e.Handled = true;
                return;
            }
        }

        List<MacStatusBarItem> clickables = GetClickableItems();
        if (clickables.Count == 0)
            return;

        switch (e.Key)
        {
            case MacKey.Right:
                _focusedClickableIndex = (_focusedClickableIndex + 1) % clickables.Count;
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Left:
                _focusedClickableIndex = _focusedClickableIndex <= 0
                    ? clickables.Count - 1
                    : _focusedClickableIndex - 1;
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Enter:
            case MacKey.Space:
                if (_focusedClickableIndex < 0 || _focusedClickableIndex >= clickables.Count)
                    _focusedClickableIndex = 0;
                MacStatusBarItem target = clickables[_focusedClickableIndex];
                target.OnClick?.Invoke();
                ItemClicked?.Invoke(target);
                e.Handled = true;
                break;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float barH = EffectiveTheme.IsLiquidGlass ? 28f : 26f;
        float slotAvailH = Math.Max(0f, barH - 4f);

        if (_leftSlot != null && _leftSlot.IsVisible)
            _leftSlot.Measure(new MacSize(float.PositiveInfinity, slotAvailH));
        if (_centerSlot != null && _centerSlot.IsVisible)
            _centerSlot.Measure(new MacSize(float.PositiveInfinity, slotAvailH));
        if (_rightSlot != null && _rightSlot.IsVisible)
            _rightSlot.Measure(new MacSize(float.PositiveInfinity, slotAvailH));

        float w = float.IsInfinity(availableSize.Width) ? 480f : availableSize.Width;
        return new MacSize(Math.Max(180f, w), barH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        ComputeLayout(bounds);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;

        // Subtle frosted / chrome status bar background
        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(Bounds, MacCornerRadius.Zero, theme.SidebarGlass, squircle: false);
            canvas.DrawLine(
                new MacPoint(Bounds.Left, Bounds.Top + 1.5f),
                new MacPoint(Bounds.Right, Bounds.Top + 1.5f),
                ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.14 : 0.65)),
                0.75f,
                roundCap: false);
        }
        else
        {
            canvas.DrawRect(Bounds, new MacSolidBrush(ApplyElementOpacity(theme.TitleBarBackground)));
        }

        // Crisp 1px top hairline separator
        canvas.DrawLine(
            new MacPoint(Bounds.Left, Bounds.Top + 0.5f),
            new MacPoint(Bounds.Right, Bounds.Top + 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        // Activity / progress badge
        if (!_activityRect.IsEmpty)
            RenderActivityBadge(canvas, _activityRect, theme);

        // Declarative status items
        List<MacStatusBarItem> clickables = GetClickableItems();
        MacStatusBarItem? keyboardFocusedItem = (IsFocused && _focusedClickableIndex >= 0 && _focusedClickableIndex < clickables.Count)
            ? clickables[_focusedClickableIndex]
            : null;

        for (int i = 0; i < _itemHitBoxes.Count; i++)
        {
            ItemHitBox hit = _itemHitBoxes[i];
            bool isCenter = hit.Item.Alignment == MacStatusBarAlignment.Center;
            if (isCenter && !_centerClipRect.IsEmpty)
            {
                canvas.Save();
                canvas.ClipRect(_centerClipRect);
            }

            RenderStatusItem(
                canvas,
                hit.Item,
                hit.Rect,
                theme,
                isHovered: hit.Item.EffectivelyClickable && string.Equals(_hoveredItemId, hit.Item.Id, StringComparison.Ordinal),
                isPressed: hit.Item.EffectivelyClickable && string.Equals(_pressedItemId, hit.Item.Id, StringComparison.Ordinal),
                isKeyboardFocused: ReferenceEquals(hit.Item, keyboardFocusedItem));

            if (isCenter && !_centerClipRect.IsEmpty)
            {
                canvas.Restore();
            }
        }

        // Built-in compact zoom control
        if (_showZoomControl && !_zoomTrackRect.IsEmpty)
            RenderZoomControl(canvas, theme);
    }

    private void RenderActivityBadge(IMacCanvas canvas, MacRect rect, MacTheme theme)
    {
        float x = rect.X + ItemPillPadX;

        if (_isBusy)
        {
            const float spinnerSize = 11f;
            MacRect spinnerRect = new(x, rect.Y + (rect.Height - spinnerSize) * 0.5f, spinnerSize, spinnerSize);
            DrawMiniSpinner(canvas, spinnerRect, theme);
            x = spinnerRect.Right + 5f;
        }

        string text = ResolveActivityDisplayText();
        if (!string.IsNullOrEmpty(text) && rect.Right > x)
        {
            MacTextStyle style = CreateItemTextStyle(theme, ApplyElementOpacity(theme.SecondaryLabelColor));
            canvas.DrawText(text, new MacRect(x, rect.Y, Math.Max(0f, rect.Right - x), rect.Height), style);
        }
    }

    private void DrawMiniSpinner(IMacCanvas canvas, MacRect bounds, MacTheme theme)
    {
        const int spokeCount = 12;
        float size = Math.Min(bounds.Width, bounds.Height);
        float cx = bounds.CenterX;
        float cy = bounds.CenterY;
        float outerR = size * 0.46f;
        float innerR = size * 0.22f;
        MacColor baseColor = theme.IsDark ? MacColor.White : MacColor.FromHex("#3A3A3C");
        int headStep = (int)Math.Floor(_spinnerElapsed * 12.0) % spokeCount;
        if (headStep < 0)
            headStep += spokeCount;
        _lastSpinnerStep = headStep;

        for (int i = 0; i < spokeCount; i++)
        {
            double angle = (i * 2.0 * Math.PI / spokeCount) - (Math.PI * 0.5);
            float cos = (float)Math.Cos(angle);
            float sin = (float)Math.Sin(angle);
            int dist = (headStep - i + spokeCount) % spokeCount;
            double alpha = 0.16 + 0.84 * Math.Pow(1.0 - (dist / (double)spokeCount), 1.8);

            canvas.DrawLine(
                new MacPoint(cx + cos * innerR, cy + sin * innerR),
                new MacPoint(cx + cos * outerR, cy + sin * outerR),
                ApplyElementOpacity(baseColor.WithOpacity(alpha)),
                1.15f,
                roundCap: true);
        }
    }

    private void RenderStatusItem(
        IMacCanvas canvas,
        MacStatusBarItem item,
        MacRect rect,
        MacTheme theme,
        bool isHovered,
        bool isPressed,
        bool isKeyboardFocused)
    {
        MacCornerRadius pillCorner = new(theme.IsLiquidGlass ? 6f : 4f);

        if (isHovered || isPressed)
        {
            MacButtonChrome.DrawSoftHoverPill(
                canvas,
                rect,
                pillCorner,
                theme,
                isHovered,
                isPressed,
                ApplyElementOpacity,
                squircle: true);
        }

        if (isKeyboardFocused)
        {
            canvas.DrawRoundRect(
                rect,
                pillCorner,
                fill: null,
                stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(0.75)),
                strokeWidth: 1f,
                squircle: true);
        }

        float x = rect.X + ItemPillPadX;

        // Optional live status dot (green/amber/red/etc.)
        if (item.StatusDotColor.HasValue)
        {
            const float dotSize = 6.5f;
            MacRect dotRect = new(x, rect.Y + (rect.Height - dotSize) * 0.5f, dotSize, dotSize);
            if (theme.IsLiquidGlass || theme.IsDark)
            {
                canvas.DrawEllipse(
                    dotRect.Inflate(1.5f, 1.5f),
                    new MacSolidBrush(ApplyElementOpacity(item.StatusDotColor.Value.WithOpacity(0.24))));
            }
            canvas.DrawEllipse(dotRect, new MacSolidBrush(ApplyElementOpacity(item.StatusDotColor.Value)));
            x = dotRect.Right + 5f;
        }

        // Optional icon
        if (item.Icon != MacIconGlyph.None)
        {
            const float iconSize = 12f;
            MacRect iconRect = new(x, rect.Y + (rect.Height - iconSize) * 0.5f, iconSize, iconSize);
            MacColor iconCol = isHovered ? theme.LabelColor : theme.SecondaryLabelColor;
            MacGlyphPaths.DrawGlyph(canvas, item.Icon, iconRect, ApplyElementOpacity(iconCol), 1.45f);
            x = iconRect.Right + 5f;
        }

        // Text label
        if (!string.IsNullOrEmpty(item.Text) && rect.Right > x)
        {
            MacColor fg = (isHovered || isPressed) ? theme.LabelColor : theme.SecondaryLabelColor;
            MacTextStyle style = CreateItemTextStyle(theme, ApplyElementOpacity(fg));
            canvas.DrawText(item.Text, new MacRect(x, rect.Y, Math.Max(0f, rect.Right - x - 2f), rect.Height), style);
        }
    }

    private void RenderZoomControl(IMacCanvas canvas, MacTheme theme)
    {
        MacCornerRadius btnCorner = new(4f);

        // Minus button
        if (_zoomMinusHovered)
            MacButtonChrome.DrawSoftHoverPill(canvas, _zoomMinusRect, btnCorner, theme, true, false, ApplyElementOpacity, squircle: true);
        MacGlyphPaths.DrawGlyph(
            canvas,
            MacIconGlyph.Minus,
            _zoomMinusRect.Deflate(3.5f),
            ApplyElementOpacity(_zoomMinusHovered ? theme.LabelColor : theme.SecondaryLabelColor),
            1.4f);

        // Compact slider track + accent fill + white knob
        const float thumbSize = 10f;
        const float trackH = 3f;
        float trackLeft = _zoomTrackRect.Left + thumbSize * 0.5f;
        float trackW = Math.Max(1f, _zoomTrackRect.Width - thumbSize);
        float trackY = _zoomTrackRect.CenterY - trackH * 0.5f;
        MacRect trackRect = new(trackLeft, trackY, trackW, trackH);

        MacColor trackBg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.16)
            : MacColor.FromRgba(0, 0, 0, 0.12);
        canvas.DrawRoundRect(trackRect, new MacCornerRadius(trackH * 0.5f), new MacSolidBrush(ApplyElementOpacity(trackBg)), squircle: false);

        float ratio = _maxZoomPercent > _minZoomPercent
            ? MathHelper.Clamp((_zoomPercent - _minZoomPercent) / (float)(_maxZoomPercent - _minZoomPercent), 0f, 1f)
            : 0f;
        float fillW = trackW * ratio;
        if (fillW > 0.5f)
        {
            canvas.DrawRoundRect(
                new MacRect(trackLeft, trackY, fillW, trackH),
                new MacCornerRadius(trackH * 0.5f),
                new MacSolidBrush(ApplyElementOpacity(theme.AccentColor)),
                squircle: false);
        }

        float thumbCx = trackLeft + fillW;
        MacRect thumbRect = new(thumbCx - thumbSize * 0.5f, _zoomTrackRect.CenterY - thumbSize * 0.5f, thumbSize, thumbSize);
        canvas.DrawEllipse(
            thumbRect,
            new MacSolidBrush(ApplyElementOpacity(MacColor.White)),
            ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.35 : 0.22)),
            0.85f);

        // Plus button
        if (_zoomPlusHovered)
            MacButtonChrome.DrawSoftHoverPill(canvas, _zoomPlusRect, btnCorner, theme, true, false, ApplyElementOpacity, squircle: true);
        MacGlyphPaths.DrawGlyph(
            canvas,
            MacIconGlyph.Plus,
            _zoomPlusRect.Deflate(3.5f),
            ApplyElementOpacity(_zoomPlusHovered ? theme.LabelColor : theme.SecondaryLabelColor),
            1.4f);

        // Percentage label (click resets to 100%)
        if (_zoomLabelHovered)
            MacButtonChrome.DrawSoftHoverPill(canvas, _zoomLabelRect, btnCorner, theme, true, false, ApplyElementOpacity, squircle: true);

        string zoomText = _zoomPercent.ToString(CultureInfo.InvariantCulture) + "%";
        MacTextStyle zoomStyle = theme.Typography.GetStyle(
            MacTypographyRole.Subheadline,
            ApplyElementOpacity(_zoomLabelHovered ? theme.LabelColor : theme.SecondaryLabelColor),
            MacTextAlignment.Center) with
        {
            FontSize = 11f,
            Weight = MacFontWeight.Medium,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };
        canvas.DrawText(zoomText, _zoomLabelRect, zoomStyle);
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.StatusBar;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Status Bar";
    }

    public override string? GetAccessibilityValue()
    {
        var parts = new List<string>(_items.Count + 2);

        string activity = ResolveActivityDisplayText();
        if (!string.IsNullOrWhiteSpace(activity))
            parts.Add(activity.Trim());

        AppendVisibleZoneTexts(MacStatusBarAlignment.Left, parts);
        AppendVisibleZoneTexts(MacStatusBarAlignment.Center, parts);
        AppendVisibleZoneTexts(MacStatusBarAlignment.Right, parts);

        if (_showZoomControl)
            parts.Add(_zoomPercent.ToString(CultureInfo.InvariantCulture) + "%");

        return parts.Count > 0 ? string.Join(" | ", parts) : null;
    }

    private void AppendVisibleZoneTexts(MacStatusBarAlignment alignment, List<string> target)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            MacStatusBarItem item = _items[i];
            if (item.IsVisible && item.Alignment == alignment && !string.IsNullOrWhiteSpace(item.Text))
                target.Add(item.Text.Trim());
        }
    }
}

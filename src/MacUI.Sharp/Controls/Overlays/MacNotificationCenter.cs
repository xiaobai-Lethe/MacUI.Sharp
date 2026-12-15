using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Represents a single macOS Notification Center banner item displayed by <see cref="MacNotificationCenter"/>.
/// Supports application metadata, semantic severity, optional action button, lifetime auto-dismiss, and spring slide animation.
/// </summary>
public sealed class MacNotificationItem
{
    private double _durationSeconds = 5.0;

    public MacNotificationItem()
    {
        SlideProgress = new SpringAnimation(MacSprings.Smooth, initialValue: 0.0);
        SlideProgress.SetTarget(1.0);
    }

    public MacNotificationItem(
        string title,
        string message,
        MacAlertSeverity severity = MacAlertSeverity.Info,
        string appName = "MacUI.Sharp",
        string timestampText = "now",
        string? actionText = null,
        Action? onAction = null,
        Action? onDismiss = null,
        double durationSeconds = 5.0,
        string? id = null)
        : this()
    {
        if (!string.IsNullOrWhiteSpace(id))
            Id = id!;

        AppName = appName ?? string.Empty;
        Title = title ?? string.Empty;
        Message = message ?? string.Empty;
        TimestampText = timestampText ?? string.Empty;
        Severity = severity;
        ActionText = string.IsNullOrWhiteSpace(actionText) ? null : actionText!.Trim();
        OnAction = onAction;
        OnDismiss = onDismiss;
        DurationSeconds = durationSeconds;
        RemainingSeconds = DurationSeconds;
    }

    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    public string AppName { get; set; } = "MacUI.Sharp";

    public string Title { get; set; } = string.Empty;

    public string Message { get; set; } = string.Empty;

    public string TimestampText { get; set; } = "now";

    public MacAlertSeverity Severity { get; set; } = MacAlertSeverity.Info;

    public string? ActionText { get; set; }

    public MacIconGlyph Icon { get; set; } = MacIconGlyph.None;

    public double DurationSeconds
    {
        get => _durationSeconds;
        set
        {
            double normalized = double.IsNaN(value) ? 5.0 : Math.Max(0.0, value);
            _durationSeconds = normalized;
            RemainingSeconds = normalized;
        }
    }

    public double RemainingSeconds { get; set; } = 5.0;

    public SpringAnimation SlideProgress { get; }

    public Action? OnAction { get; set; }

    public Action? OnDismiss { get; set; }

    public bool IsDismissing { get; internal set; }

    internal bool DismissEventRaised { get; set; }
}

/// <summary>
/// Authentic Apple macOS top-right Notification Center floating frosted card stack.
/// Renders rounded 16px vibrancy cards (<see cref="MacTheme.OverlayGlass"/> + <see cref="MacTheme.PopupShadow"/>),
/// Squircle app emblem, bold title and timestamp, 2-line body copy, authentic macOS top-left hover close pill,
/// and optional interactive action button without blocking pointer input outside the cards.
/// </summary>
public class MacNotificationCenter : MacElement
{
    private const float CardCornerRadius = 16f;
    private const float AppIconSize = 38f;
    private const float ClosePillSize = 22f;
    private const float CardPaddingH = 14f;
    private const float CardPaddingV = 12f;
    private const float IconGap = 12f;
    private const float ActionButtonHeight = 24f;
    private const float BodyLineHeight = 16f;
    private const float MaxBodyHeight = BodyLineHeight * 2f;

    private readonly List<MacNotificationItem> _items = new();
    private readonly List<NotificationLayoutEntry> _layoutEntries = new();

    private int _maxVisible = 5;
    private float _cardWidth = 340f;
    private float _topOffset = 14f;
    private float _rightOffset = 14f;
    private float _cardSpacing = 10f;

    private string? _hoveredCardId;
    private string? _hoveredCloseId;
    private string? _hoveredActionId;
    private string? _pressedCloseId;
    private string? _pressedActionId;

    public event Action<MacNotificationItem>? NotificationDismissed;

    public IReadOnlyList<MacNotificationItem> Items => _items;

    public int MaxVisible
    {
        get => _maxVisible;
        set
        {
            int clamped = Math.Max(1, value);
            if (_maxVisible == clamped)
                return;

            _maxVisible = clamped;
            TrimOverflowNotifications();
            InvalidateVisual();
        }
    }

    public float CardWidth
    {
        get => _cardWidth;
        set
        {
            float clamped = Math.Max(220f, value);
            if (MathHelper.Approximately(_cardWidth, clamped))
                return;

            _cardWidth = clamped;
            InvalidateVisual();
        }
    }

    public float TopOffset
    {
        get => _topOffset;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_topOffset, clamped))
                return;

            _topOffset = clamped;
            InvalidateVisual();
        }
    }

    public float RightOffset
    {
        get => _rightOffset;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_rightOffset, clamped))
                return;

            _rightOffset = clamped;
            InvalidateVisual();
        }
    }

    public float CardSpacing
    {
        get => _cardSpacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_cardSpacing, clamped))
                return;

            _cardSpacing = clamped;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Presents a pre-constructed <see cref="MacNotificationItem"/> in the top-right notification stack.
    /// </summary>
    public MacNotificationItem Show(MacNotificationItem item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));

        item.IsDismissing = false;
        item.DismissEventRaised = false;
        if (item.DurationSeconds > 0.0 && item.RemainingSeconds <= 0.0)
        {
            item.RemainingSeconds = item.DurationSeconds;
        }
        item.SlideProgress.SetTarget(1.0);

        _items.Add(item);
        TrimOverflowNotifications();

        if (!Bounds.IsEmpty)
            RebuildLayout(Bounds, EffectiveTheme);

        InvalidateVisual();
        return item;
    }

    /// <summary>
    /// Creates and displays a new macOS notification banner with optional action callback and lifetime.
    /// </summary>
    public MacNotificationItem Show(
        string title,
        string message,
        MacAlertSeverity severity = MacAlertSeverity.Info,
        string? actionText = null,
        Action? onAction = null,
        double durationSeconds = 5.0)
    {
        var item = new MacNotificationItem(
            title: title,
            message: message,
            severity: severity,
            actionText: actionText,
            onAction: onAction,
            durationSeconds: durationSeconds);

        return Show(item);
    }

    /// <summary>
    /// Smoothly dismisses the notification matching <paramref name="id"/>.
    /// </summary>
    public bool Dismiss(string id)
    {
        if (string.IsNullOrEmpty(id))
            return false;

        for (int i = 0; i < _items.Count; i++)
        {
            MacNotificationItem item = _items[i];
            if (string.Equals(item.Id, id, StringComparison.Ordinal))
            {
                BeginDismiss(item);
                InvalidateVisual();
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Immediately clears all active notifications.
    /// </summary>
    public void Clear()
    {
        if (_items.Count == 0)
            return;

        MacNotificationItem[] snapshot = _items.ToArray();
        _items.Clear();
        _layoutEntries.Clear();
        ResetPointerState();
        InvalidateVisual();

        for (int i = 0; i < snapshot.Length; i++)
        {
            RaiseDismissedOnce(snapshot[i]);
        }
    }

    protected override bool CanCullSubtreeByBounds => false;

    public override bool HasActiveAnimation
    {
        get
        {
            for (int i = 0; i < _items.Count; i++)
            {
                MacNotificationItem item = _items[i];
                if (item.IsDismissing || !item.SlideProgress.IsSettled)
                    return true;
                bool isHovered = string.Equals(_hoveredCardId, item.Id, StringComparison.Ordinal);
                if (!isHovered && item.DurationSeconds > 0.0 && !double.IsInfinity(item.DurationSeconds))
                    return true;
            }
            return base.HasActiveAnimation;
        }
    }

    public override double? GetNextAnimationWakeDelaySeconds()
    {
        if (_items.Count == 0)
            return null;

        double? minCountdown = null;
        for (int i = 0; i < _items.Count; i++)
        {
            MacNotificationItem item = _items[i];
            if (item.IsDismissing || !item.SlideProgress.IsSettled)
                return 0.0;

            bool isHovered = string.Equals(_hoveredCardId, item.Id, StringComparison.Ordinal);
            if (!isHovered && item.DurationSeconds > 0.0 && !double.IsInfinity(item.DurationSeconds))
            {
                double remaining = Math.Max(0.02, item.RemainingSeconds);
                if (!minCountdown.HasValue || remaining < minCountdown.Value)
                    minCountdown = remaining;
            }
        }

        return minCountdown;
    }

    public override void OnAnimationTick(double deltaTime)
    {
        if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0 || _items.Count == 0)
            return;

        bool visualDirty = false;
        List<MacNotificationItem>? removed = null;

        for (int i = 0; i < _items.Count; i++)
        {
            MacNotificationItem item = _items[i];
            bool justBeganDismiss = false;

            bool isHovered = string.Equals(_hoveredCardId, item.Id, StringComparison.Ordinal);
            if (!item.IsDismissing &&
                !isHovered &&
                item.DurationSeconds > 0.0 &&
                !double.IsInfinity(item.DurationSeconds))
            {
                item.RemainingSeconds = Math.Max(0.0, item.RemainingSeconds - deltaTime);
                if (item.RemainingSeconds <= 0.0)
                {
                    BeginDismiss(item);
                    justBeganDismiss = true;
                    visualDirty = true;
                }
            }

            if (!justBeganDismiss && item.SlideProgress.Step(deltaTime))
            {
                visualDirty = true;
            }

            if (item.IsDismissing && (item.SlideProgress.IsSettled || item.SlideProgress.Value <= 0.015))
            {
                removed ??= new List<MacNotificationItem>();
                removed.Add(item);
                visualDirty = true;
            }
        }

        if (removed != null)
        {
            for (int i = 0; i < removed.Count; i++)
            {
                MacNotificationItem item = removed[i];
                _items.Remove(item);
                ClearPointerStateFor(item.Id);
                RaiseDismissedOnce(item);
            }
        }

        if (visualDirty)
        {
            if (!Bounds.IsEmpty)
                RebuildLayout(Bounds, EffectiveTheme);
            InvalidateVisual();
        }
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || _items.Count == 0 || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        if (_layoutEntries.Count == 0)
            RebuildLayout(Bounds, EffectiveTheme);

        return FindEntryIndexAt(localPoint) >= 0 ? this : null;
    }

    protected override bool HitTestSelf(MacPoint point) => FindEntryIndexAt(point) >= 0;

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled || _items.Count == 0)
            return;

        if (_layoutEntries.Count == 0 && !Bounds.IsEmpty)
            RebuildLayout(Bounds, EffectiveTheme);

        int idx = FindEntryIndexAt(e.Position);
        string? nextCard = null;
        string? nextClose = null;
        string? nextAction = null;

        if (idx >= 0)
        {
            NotificationLayoutEntry entry = _layoutEntries[idx];
            nextCard = entry.Item.Id;

            if (entry.ClosePillRect.Inflate(2f, 2f).Contains(e.Position))
            {
                nextClose = entry.Item.Id;
            }
            else if (!entry.ActionButtonRect.IsEmpty && entry.ActionButtonRect.Contains(e.Position))
            {
                nextAction = entry.Item.Id;
            }
        }

        bool changed =
            !string.Equals(_hoveredCardId, nextCard, StringComparison.Ordinal) ||
            !string.Equals(_hoveredCloseId, nextClose, StringComparison.Ordinal) ||
            !string.Equals(_hoveredActionId, nextAction, StringComparison.Ordinal);

        if (changed)
        {
            _hoveredCardId = nextCard;
            _hoveredCloseId = nextClose;
            _hoveredActionId = nextAction;
            Cursor = (_hoveredCloseId != null || _hoveredActionId != null)
                ? MacCursorType.Hand
                : MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredCardId != null || _hoveredCloseId != null || _hoveredActionId != null)
        {
            _hoveredCardId = null;
            _hoveredCloseId = null;
            _hoveredActionId = null;
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled || _items.Count == 0)
            return;

        if (_layoutEntries.Count == 0 && !Bounds.IsEmpty)
            RebuildLayout(Bounds, EffectiveTheme);

        int idx = FindEntryIndexAt(e.Position);
        if (idx < 0)
            return;

        NotificationLayoutEntry entry = _layoutEntries[idx];
        _hoveredCardId = entry.Item.Id;

        if (entry.ClosePillRect.Inflate(2f, 2f).Contains(e.Position))
        {
            _pressedCloseId = entry.Item.Id;
            _pressedActionId = null;
            e.Handled = true;
            InvalidateVisual();
        }
        else if (!entry.ActionButtonRect.IsEmpty && entry.ActionButtonRect.Contains(e.Position))
        {
            _pressedActionId = entry.Item.Id;
            _pressedCloseId = null;
            e.Handled = true;
            InvalidateVisual();
        }
        else
        {
            // Capture click inside the card so it does not leak through to underlying content
            e.Handled = true;
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedCloseId == null && _pressedActionId == null)
            return;

        string? closeId = _pressedCloseId;
        string? actionId = _pressedActionId;
        _pressedCloseId = null;
        _pressedActionId = null;
        e.Handled = true;

        int idx = FindEntryIndexAt(e.Position);
        if (IsEnabled && idx >= 0)
        {
            NotificationLayoutEntry entry = _layoutEntries[idx];
            if (closeId != null &&
                string.Equals(entry.Item.Id, closeId, StringComparison.Ordinal) &&
                entry.ClosePillRect.Inflate(3f, 3f).Contains(e.Position))
            {
                Dismiss(closeId);
                return;
            }

            if (actionId != null &&
                string.Equals(entry.Item.Id, actionId, StringComparison.Ordinal) &&
                !entry.ActionButtonRect.IsEmpty &&
                entry.ActionButtonRect.Contains(e.Position))
            {
                Action? callback = entry.Item.OnAction;
                callback?.Invoke();
                Dismiss(actionId);
                return;
            }
        }

        InvalidateVisual();
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 0f : availableSize.Width;
        float h = float.IsInfinity(availableSize.Height) ? 0f : availableSize.Height;
        return new MacSize(w, h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        RebuildLayout(bounds, EffectiveTheme);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (_items.Count == 0 || Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        RebuildLayout(Bounds, theme);

        for (int i = _layoutEntries.Count - 1; i >= 0; i--)
        {
            DrawNotificationCard(canvas, theme, _layoutEntries[i]);
        }
    }

    private void TrimOverflowNotifications()
    {
        int activeCount = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            if (!_items[i].IsDismissing)
                activeCount++;
        }

        if (activeCount <= _maxVisible)
            return;

        int toDismiss = activeCount - _maxVisible;
        for (int i = 0; i < _items.Count && toDismiss > 0; i++)
        {
            if (!_items[i].IsDismissing)
            {
                BeginDismiss(_items[i]);
                toDismiss--;
            }
        }
    }

    private void BeginDismiss(MacNotificationItem item)
    {
        if (item.IsDismissing)
            return;

        item.IsDismissing = true;
        item.RemainingSeconds = 0.0;
        item.SlideProgress.SetTarget(0.0);
        RaiseDismissedOnce(item);
    }

    private void RaiseDismissedOnce(MacNotificationItem item)
    {
        if (item.DismissEventRaised)
            return;

        item.DismissEventRaised = true;
        item.OnDismiss?.Invoke();
        NotificationDismissed?.Invoke(item);
    }

    private void ResetPointerState()
    {
        _hoveredCardId = null;
        _hoveredCloseId = null;
        _hoveredActionId = null;
        _pressedCloseId = null;
        _pressedActionId = null;
        Cursor = MacCursorType.Arrow;
    }

    private void ClearPointerStateFor(string id)
    {
        if (string.Equals(_hoveredCardId, id, StringComparison.Ordinal))
            _hoveredCardId = null;
        if (string.Equals(_hoveredCloseId, id, StringComparison.Ordinal))
            _hoveredCloseId = null;
        if (string.Equals(_hoveredActionId, id, StringComparison.Ordinal))
            _hoveredActionId = null;
        if (string.Equals(_pressedCloseId, id, StringComparison.Ordinal))
            _pressedCloseId = null;
        if (string.Equals(_pressedActionId, id, StringComparison.Ordinal))
            _pressedActionId = null;

        if (_hoveredCloseId == null && _hoveredActionId == null)
            Cursor = MacCursorType.Arrow;
    }

    private void RebuildLayout(MacRect bounds, MacTheme theme)
    {
        _layoutEntries.Clear();
        if (_items.Count == 0 || bounds.IsEmpty)
            return;

        float cardW = Math.Max(200f, Math.Min(_cardWidth, bounds.Width - _rightOffset * 2f));
        float textW = Math.Max(80f, cardW - CardPaddingH * 2f - AppIconSize - IconGap);
        MacTextStyle bodyStyle = CreateBodyStyle(theme, theme.SecondaryLabelColor);
        MacTextStyle actionStyle = CreateActionButtonTextStyle(theme, theme.LabelColor);

        float y = bounds.Top + _topOffset;
        int added = 0;

        // Newest notification card sits prominently at top-right, older cards stack neatly below
        for (int i = _items.Count - 1; i >= 0 && added < _maxVisible; i--)
        {
            MacNotificationItem item = _items[i];
            float progress = MathHelper.Clamp((float)item.SlideProgress.Value, 0f, 1f);
            if (item.IsDismissing && progress <= 0.005f)
                continue;

            bool hasAppName = !string.IsNullOrWhiteSpace(item.AppName);
            bool hasTitle = !string.IsNullOrWhiteSpace(item.Title);
            bool hasBody = !string.IsNullOrWhiteSpace(item.Message);
            bool hasAction = !string.IsNullOrWhiteSpace(item.ActionText);

            float textBlockH = 0f;
            if (hasAppName)
                textBlockH += 14f;
            if (hasTitle)
                textBlockH += (hasAppName ? 1f : 0f) + 17.5f;

            float bodyH = 0f;
            if (hasBody)
            {
                float measuredBody = MacTextMetrics.Measure(item.Message, bodyStyle, textW).Height;
                bodyH = Math.Min(MaxBodyHeight, Math.Max(BodyLineHeight, measuredBody));
                textBlockH += (textBlockH > 0f ? 2.5f : 0f) + bodyH;
            }

            float contentH = Math.Max(AppIconSize, textBlockH);
            if (hasAction)
                contentH += 9f + ActionButtonHeight;

            float cardH = CardPaddingV * 2f + contentH;

            float slideOffsetX = (1f - progress) * (item.IsDismissing ? 72f : 44f);
            float cardX = bounds.Right - _rightOffset - cardW + slideOffsetX;
            MacRect cardRect = new(cardX, y, cardW, cardH);

            // Authentic macOS top-left overlapping circular close pill
            MacRect closePillRect = new(
                cardRect.Left - 7f,
                cardRect.Top - 7f,
                ClosePillSize,
                ClosePillSize);

            MacRect actionRect = MacRect.Empty;
            if (hasAction)
            {
                float labelW = (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(item.ActionText!, actionStyle));
                float btnW = MathHelper.Clamp(labelW + 22f, 64f, cardW - CardPaddingH * 2f);
                actionRect = new MacRect(
                    cardRect.Right - CardPaddingH - btnW,
                    cardRect.Bottom - CardPaddingV - ActionButtonHeight,
                    btnW,
                    ActionButtonHeight);
            }

            _layoutEntries.Add(new NotificationLayoutEntry(
                item,
                cardRect,
                closePillRect,
                actionRect,
                bodyH,
                progress));

            float slotScale = item.IsDismissing ? progress : MathHelper.Clamp(0.45f + 0.55f * progress, 0f, 1f);
            y += (cardH + _cardSpacing) * slotScale;
            added++;
        }
    }

    private int FindEntryIndexAt(MacPoint point)
    {
        for (int i = 0; i < _layoutEntries.Count; i++)
        {
            NotificationLayoutEntry entry = _layoutEntries[i];
            if (entry.CardRect.Contains(point))
                return i;

            if (string.Equals(_hoveredCardId, entry.Item.Id, StringComparison.Ordinal) &&
                entry.ClosePillRect.Inflate(2f, 2f).Contains(point))
            {
                return i;
            }
        }

        return -1;
    }

    private void DrawNotificationCard(IMacCanvas canvas, MacTheme theme, NotificationLayoutEntry entry)
    {
        MacNotificationItem item = entry.Item;
        float progress = entry.Progress;
        float visualAlpha = item.IsDismissing
            ? progress
            : MathHelper.Clamp(0.16f + 0.84f * progress, 0f, 1f);
        float alpha = visualAlpha * EffectiveOpacity;

        if (alpha <= 0.01f)
            return;

        MacRect cardRect = entry.CardRect;
        MacCornerRadius corner = new(CardCornerRadius);
        MacColor severityColor = ResolveSeverityColor(item.Severity, theme);
        bool isCardHovered = string.Equals(_hoveredCardId, item.Id, StringComparison.Ordinal);

        // 1. Multi-layer macOS Notification Center floating shadow
        MacBoxShadow shadow = theme.PopupShadow with
        {
            Color = theme.PopupShadow.Color.MultiplyOpacity(alpha)
        };
        canvas.DrawShadow(cardRect, corner, shadow, squircle: true);

        // 2. Frosted OverlayGlass backdrop surface + specular outer rim
        MacColor glassTint = isCardHovered
            ? (theme.IsDark ? theme.OverlayGlass.TintColor.Lighten(4) : theme.OverlayGlass.TintColor.Lighten(2))
            : theme.OverlayGlass.TintColor;

        MacBackdropBlurStyle cardGlass = new(
            BlurRadius: theme.OverlayGlass.BlurRadius,
            TintColor: glassTint.MultiplyOpacity(alpha),
            SpecularBorderColor: theme.OverlayGlass.SpecularBorderColor.MultiplyOpacity(alpha),
            BorderThickness: theme.OverlayGlass.BorderThickness,
            NoiseOpacity: theme.OverlayGlass.NoiseOpacity,
            TopSpecularHighlight: theme.OverlayGlass.TopSpecularHighlight?.MultiplyOpacity(alpha));

        canvas.DrawBackdropBlur(cardRect, corner, cardGlass, squircle: true);
        canvas.DrawRoundRect(
            cardRect,
            corner,
            fill: null,
            stroke: theme.OverlayGlass.SpecularBorderColor.MultiplyOpacity(alpha),
            strokeWidth: theme.OverlayGlass.BorderThickness,
            squircle: true);

        // 3. Top specular highlight glint
        if (theme.OverlayGlass.TopSpecularHighlight.HasValue)
        {
            float inset = Math.Min(CardCornerRadius, cardRect.Width * 0.22f);
            canvas.DrawLine(
                new MacPoint(cardRect.Left + inset, cardRect.Top + 0.85f),
                new MacPoint(cardRect.Right - inset, cardRect.Top + 0.85f),
                theme.OverlayGlass.TopSpecularHighlight.Value.MultiplyOpacity(alpha),
                1.05f,
                roundCap: true);
        }

        // 4. App icon Squircle badge (38x38)
        float iconY = cardRect.Top + CardPaddingV + 2f;
        MacRect iconRect = new(cardRect.Left + CardPaddingH, iconY, AppIconSize, AppIconSize);
        DrawAppIconBadge(canvas, iconRect, item, severityColor, alpha);

        // 5. Text column: eyebrow (AppName + TimestampText), bold Title, 2-line Message
        float textLeft = iconRect.Right + IconGap;
        float textRight = cardRect.Right - CardPaddingH;
        float textW = Math.Max(0f, textRight - textLeft);
        float textY = cardRect.Top + CardPaddingV;

        bool hasAppName = !string.IsNullOrWhiteSpace(item.AppName);
        bool hasTimestamp = !string.IsNullOrWhiteSpace(item.TimestampText);
        bool hasTitle = !string.IsNullOrWhiteSpace(item.Title);
        bool hasBody = !string.IsNullOrWhiteSpace(item.Message);

        MacTextStyle timestampStyle = theme.Typography.Subheadline with
        {
            FontSize = 11f,
            Weight = MacFontWeight.Regular,
            Color = theme.SecondaryLabelColor.MultiplyOpacity(alpha * 0.9f),
            Alignment = MacTextAlignment.End,
            VerticalAlignment = MacVerticalAlignment.Center,
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };

        float timestampW = hasTimestamp
            ? Math.Min(textW * 0.4f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(item.TimestampText, timestampStyle)) + 4f)
            : 0f;

        if (hasAppName)
        {
            MacTextStyle appStyle = theme.Typography.Caption1 with
            {
                FontSize = 11f,
                Weight = MacFontWeight.SemiBold,
                Color = theme.SecondaryLabelColor.MultiplyOpacity(alpha),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                WordWrap = false,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            float appW = Math.Max(0f, textW - (timestampW > 0f ? timestampW + 6f : 0f));
            canvas.DrawText(item.AppName, new MacRect(textLeft, textY, appW, 14f), appStyle);

            if (hasTimestamp)
            {
                canvas.DrawText(item.TimestampText, new MacRect(textRight - timestampW, textY, timestampW, 14f), timestampStyle);
            }

            textY += 15f;
        }

        if (hasTitle)
        {
            MacTextStyle titleStyle = theme.Typography.Headline with
            {
                FontSize = 13f,
                Weight = MacFontWeight.SemiBold,
                Color = theme.LabelColor.MultiplyOpacity(alpha),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                WordWrap = false,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            float titleW = !hasAppName && hasTimestamp
                ? Math.Max(0f, textW - timestampW - 6f)
                : textW;

            canvas.DrawText(item.Title, new MacRect(textLeft, textY, titleW, 17.5f), titleStyle);

            if (!hasAppName && hasTimestamp)
            {
                canvas.DrawText(item.TimestampText, new MacRect(textRight - timestampW, textY, timestampW, 17.5f), timestampStyle);
            }

            textY += 19.5f;
        }
        else if (!hasAppName && hasTimestamp)
        {
            canvas.DrawText(item.TimestampText, new MacRect(textRight - timestampW, textY, timestampW, 14f), timestampStyle);
            textY += 16f;
        }

        if (hasBody && textW > 1f)
        {
            MacTextStyle bodyStyle = CreateBodyStyle(theme, theme.SecondaryLabelColor.MultiplyOpacity(alpha));
            MacRect bodyRect = new(textLeft, textY, textW, Math.Min(MaxBodyHeight, entry.BodyHeight + 2f));
            canvas.Save();
            canvas.ClipRect(bodyRect);
            canvas.DrawText(item.Message, bodyRect, bodyStyle);
            canvas.Restore();
        }

        // 6. Optional interactive action button
        if (!entry.ActionButtonRect.IsEmpty && !string.IsNullOrWhiteSpace(item.ActionText))
        {
            DrawActionButton(canvas, theme, entry, severityColor, alpha);
        }

        // 7. Authentic macOS hover close 'x' pill pinned at the top-left corner of the card
        if (isCardHovered && !item.IsDismissing)
        {
            DrawHoverClosePill(canvas, theme, entry, alpha);
        }
    }

    private static void DrawAppIconBadge(
        IMacCanvas canvas,
        MacRect rect,
        MacNotificationItem item,
        MacColor accent,
        float alpha)
    {
        MacCornerRadius badgeCorner = new(9.5f);

        canvas.DrawShadow(
            rect,
            badgeCorner,
            new MacBoxShadow(0f, 3f, 8f, 0f, accent.WithOpacity(0.32 * alpha)),
            squircle: true);

        canvas.DrawRoundRect(
            rect,
            badgeCorner,
            MacLinearGradientBrush.Vertical(
                accent.Lighten(14).MultiplyOpacity(alpha),
                accent.Darken(10).MultiplyOpacity(alpha)),
            stroke: MacColor.FromRgba(255, 255, 255, 0.34 * alpha),
            strokeWidth: 0.85f,
            squircle: true);

        MacColor fg = MacColor.White.MultiplyOpacity(alpha);
        if (item.Icon != MacIconGlyph.None)
        {
            MacGlyphPaths.DrawGlyph(canvas, item.Icon, rect.Deflate(9f), fg, 1.85f);
            return;
        }

        float cx = rect.CenterX;
        float cy = rect.CenterY;
        float r = rect.Width * 0.28f;

        switch (item.Severity)
        {
            case MacAlertSeverity.Success:
            {
                var check = new MacVectorPath();
                check.MoveTo(cx - r * 0.72f, cy + r * 0.04f);
                check.LineTo(cx - r * 0.18f, cy + r * 0.58f);
                check.LineTo(cx + r * 0.78f, cy - r * 0.52f);
                canvas.DrawPath(check, fill: null, stroke: fg, strokeWidth: 2.3f, roundCap: true);
                break;
            }

            case MacAlertSeverity.Warning:
            {
                canvas.DrawLine(
                    new MacPoint(cx, cy - r * 0.72f),
                    new MacPoint(cx, cy + r * 0.16f),
                    fg,
                    2.4f,
                    roundCap: true);
                canvas.DrawEllipse(
                    new MacRect(cx - 1.5f, cy + r * 0.62f - 1.5f, 3f, 3f),
                    new MacSolidBrush(fg));
                break;
            }

            case MacAlertSeverity.Error:
            {
                float d = r * 0.58f;
                canvas.DrawLine(new MacPoint(cx - d, cy - d), new MacPoint(cx + d, cy + d), fg, 2.3f, roundCap: true);
                canvas.DrawLine(new MacPoint(cx + d, cy - d), new MacPoint(cx - d, cy + d), fg, 2.3f, roundCap: true);
                break;
            }

            default:
            {
                MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Bell, rect.Deflate(9f), fg, 1.85f);
                break;
            }
        }
    }

    private void DrawActionButton(
        IMacCanvas canvas,
        MacTheme theme,
        NotificationLayoutEntry entry,
        MacColor severityColor,
        float alpha)
    {
        bool isHovered = string.Equals(_hoveredActionId, entry.Item.Id, StringComparison.Ordinal);
        bool isPressed = string.Equals(_pressedActionId, entry.Item.Id, StringComparison.Ordinal);

        MacRect rect = entry.ActionButtonRect;
        float radius = theme.IsLiquidGlass ? rect.Height * 0.5f : 6f;
        MacCornerRadius corner = new(radius);

        MacColor fill;
        MacColor border;
        MacColor textColor;

        if (isPressed)
        {
            fill = severityColor.WithOpacity(theme.IsDark ? 0.36 : 0.24);
            border = severityColor.WithOpacity(theme.IsDark ? 0.50 : 0.36);
            textColor = theme.IsDark ? severityColor.Lighten(26) : severityColor.Darken(18);
        }
        else if (isHovered)
        {
            fill = severityColor.WithOpacity(theme.IsDark ? 0.26 : 0.16);
            border = severityColor.WithOpacity(theme.IsDark ? 0.42 : 0.30);
            textColor = theme.IsDark ? severityColor.Lighten(22) : severityColor.Darken(14);
        }
        else
        {
            fill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.10)
                : MacColor.FromRgba(0, 0, 0, 0.06);
            border = theme.BorderLow;
            textColor = theme.LabelColor;
        }

        canvas.DrawRoundRect(
            rect,
            corner,
            new MacSolidBrush(fill.MultiplyOpacity(alpha)),
            stroke: border.MultiplyOpacity(alpha),
            strokeWidth: 0.85f,
            squircle: !theme.IsLiquidGlass);

        MacTextStyle btnStyle = CreateActionButtonTextStyle(theme, textColor.MultiplyOpacity(alpha));
        canvas.DrawText(entry.Item.ActionText!, rect, btnStyle);
    }

    private void DrawHoverClosePill(
        IMacCanvas canvas,
        MacTheme theme,
        NotificationLayoutEntry entry,
        float alpha)
    {
        bool isHovered = string.Equals(_hoveredCloseId, entry.Item.Id, StringComparison.Ordinal);
        bool isPressed = string.Equals(_pressedCloseId, entry.Item.Id, StringComparison.Ordinal);

        MacRect pillRect = entry.ClosePillRect;
        MacCornerRadius circleRadius = new(pillRect.Width * 0.5f);

        canvas.DrawShadow(
            pillRect,
            circleRadius,
            new MacBoxShadow(0f, 2f, 6f, 0f, MacColor.FromRgba(0, 0, 0, (theme.IsDark ? 0.52 : 0.20) * alpha)),
            squircle: false);

        MacColor bg = theme.IsDark
            ? (isPressed ? MacColor.FromRgba(82, 82, 88, 0.96) : isHovered ? MacColor.FromRgba(68, 68, 74, 0.96) : MacColor.FromRgba(52, 52, 56, 0.94))
            : (isPressed ? MacColor.FromRgba(222, 224, 228, 0.98) : isHovered ? MacColor.FromRgba(240, 242, 245, 0.98) : MacColor.FromRgba(248, 249, 251, 0.96));

        MacColor stroke = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, isHovered ? 0.30 : 0.18)
            : MacColor.FromRgba(0, 0, 0, isHovered ? 0.18 : 0.11);

        canvas.DrawEllipse(
            pillRect,
            new MacSolidBrush(bg.MultiplyOpacity(alpha)),
            stroke: stroke.MultiplyOpacity(alpha),
            strokeWidth: 0.85f);

        MacColor crossColor = isHovered || isPressed ? theme.LabelColor : theme.SecondaryLabelColor;
        MacGlyphPaths.DrawGlyph(
            canvas,
            MacIconGlyph.Close,
            pillRect.Deflate(5.5f),
            crossColor.MultiplyOpacity(alpha),
            1.65f);
    }

    private static MacColor ResolveSeverityColor(MacAlertSeverity severity, MacTheme theme) =>
        severity switch
        {
            MacAlertSeverity.Success => MacSystemColors.SystemGreen.Resolve(theme.IsDark),
            MacAlertSeverity.Warning => MacSystemColors.SystemOrange.Resolve(theme.IsDark),
            MacAlertSeverity.Error => MacSystemColors.SystemRed.Resolve(theme.IsDark),
            _ => theme.AccentColor
        };

    private static MacTextStyle CreateBodyStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Subheadline with
        {
            FontSize = 12f,
            Weight = MacFontWeight.Regular,
            LineHeight = BodyLineHeight,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private static MacTextStyle CreateActionButtonTextStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Subheadline with
        {
            FontSize = 11.5f,
            Weight = MacFontWeight.SemiBold,
            Color = color,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center,
            WordWrap = false,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private readonly struct NotificationLayoutEntry
    {
        public NotificationLayoutEntry(
            MacNotificationItem item,
            MacRect cardRect,
            MacRect closePillRect,
            MacRect actionButtonRect,
            float bodyHeight,
            float progress)
        {
            Item = item;
            CardRect = cardRect;
            ClosePillRect = closePillRect;
            ActionButtonRect = actionButtonRect;
            BodyHeight = bodyHeight;
            Progress = progress;
        }

        public MacNotificationItem Item { get; }
        public MacRect CardRect { get; }
        public MacRect ClosePillRect { get; }
        public MacRect ActionButtonRect { get; }
        public float BodyHeight { get; }
        public float Progress { get; }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.StatusBar;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Notification Center";
    }

    public override string? GetAccessibilityValue()
    {
        int activeCount = 0;
        MacNotificationItem? latest = null;
        for (int i = 0; i < _items.Count; i++)
        {
            if (!_items[i].IsDismissing)
            {
                activeCount++;
                latest = _items[i];
            }
        }

        if (activeCount == 0)
            return "0 notifications";

        if (activeCount == 1 && latest != null)
        {
            if (!string.IsNullOrWhiteSpace(latest.Title) && !string.IsNullOrWhiteSpace(latest.Message))
                return latest.Title + ": " + latest.Message;
            if (!string.IsNullOrWhiteSpace(latest.Title))
                return latest.Title;
            if (!string.IsNullOrWhiteSpace(latest.Message))
                return latest.Message;
            return "1 notification";
        }

        return string.Format(CultureInfo.InvariantCulture, "{0} notifications", activeCount);
    }
}

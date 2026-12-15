using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Represents an active floating toast pill displayed by <see cref="MacToastManager"/>.
/// Tracks lifetime countdown, smooth spring entrance/exit progress, and semantic severity.
/// </summary>
public sealed class MacToastItem
{
    public MacToastItem(
        string message,
        MacAlertSeverity severity = MacAlertSeverity.Info,
        double durationSeconds = 3.0,
        string? id = null)
    {
        Id = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N") : id!;
        Message = message ?? string.Empty;
        Severity = severity;
        DurationSeconds = double.IsNaN(durationSeconds) ? 3.0 : Math.Max(0.0, durationSeconds);
        RemainingSeconds = DurationSeconds;
        EnterProgress = new SpringAnimation(MacSprings.Snappy, initialValue: 0.0);
        EnterProgress.SetTarget(1.0);
    }

    public string Id { get; }

    public string Message { get; }

    public MacAlertSeverity Severity { get; }

    public double DurationSeconds { get; }

    public double RemainingSeconds { get; set; }

    public SpringAnimation EnterProgress { get; }

    public bool IsDismissing { get; internal set; }

    internal bool DismissEventRaised { get; set; }
}

/// <summary>
/// Top-center floating Apple Liquid Glass pill toast stack supporting severity badges,
/// spring-driven entrance and auto-dismissal motion, click-to-dismiss, and pass-through hit testing
/// so clicks outside the toast capsules never block underlying controls.
/// </summary>
public class MacToastManager : MacElement
{
    private const float PillHeight = 36f;
    private const float EmblemSize = 18f;
    private const float LeftPadding = 11f;
    private const float RightPadding = 15f;
    private const float EmblemGap = 8f;

    private readonly List<MacToastItem> _items = new();
    private readonly List<ToastLayoutEntry> _layoutEntries = new();

    private int _maxVisible = 4;
    private float _topOffset = 16f;
    private float _spacing = 8f;
    private float _maxPillWidth = 440f;

    private string? _hoveredId;
    private string? _pressedId;

    public event Action<MacToastItem>? ToastDismissed;

    public IReadOnlyList<MacToastItem> Items => _items;

    public int MaxVisible
    {
        get => _maxVisible;
        set
        {
            int clamped = Math.Max(1, value);
            if (_maxVisible == clamped)
                return;

            _maxVisible = clamped;
            TrimOverflowToasts();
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

    public float Spacing
    {
        get => _spacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_spacing, clamped))
                return;

            _spacing = clamped;
            InvalidateVisual();
        }
    }

    public float MaxPillWidth
    {
        get => _maxPillWidth;
        set
        {
            float clamped = Math.Max(120f, value);
            if (MathHelper.Approximately(_maxPillWidth, clamped))
                return;

            _maxPillWidth = clamped;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Enqueues and displays a new floating toast pill with the specified severity and lifetime.
    /// </summary>
    public MacToastItem Show(
        string message,
        MacAlertSeverity severity = MacAlertSeverity.Info,
        double durationSeconds = 3.0)
    {
        var item = new MacToastItem(message, severity, durationSeconds);
        _items.Add(item);
        TrimOverflowToasts();

        if (!Bounds.IsEmpty)
            RebuildLayout(Bounds, EffectiveTheme);

        InvalidateVisual();
        return item;
    }

    public MacToastItem Success(string message, double durationSeconds = 3.0) =>
        Show(message, MacAlertSeverity.Success, durationSeconds);

    public MacToastItem Warning(string message, double durationSeconds = 3.0) =>
        Show(message, MacAlertSeverity.Warning, durationSeconds);

    public MacToastItem Error(string message, double durationSeconds = 3.0) =>
        Show(message, MacAlertSeverity.Error, durationSeconds);

    /// <summary>
    /// Initiates smooth spring dismissal of the toast with the matching <paramref name="id"/>.
    /// </summary>
    public bool Dismiss(string id)
    {
        if (string.IsNullOrEmpty(id))
            return false;

        for (int i = 0; i < _items.Count; i++)
        {
            MacToastItem item = _items[i];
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
    /// Immediately clears all active and dismissing toasts.
    /// </summary>
    public void Clear()
    {
        if (_items.Count == 0)
            return;

        MacToastItem[] snapshot = _items.ToArray();
        _items.Clear();
        _layoutEntries.Clear();
        _hoveredId = null;
        _pressedId = null;
        Cursor = MacCursorType.Arrow;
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
                MacToastItem item = _items[i];
                if (item.IsDismissing || !item.EnterProgress.IsSettled)
                    return true;
                if (item.DurationSeconds > 0.0 &&
                    !double.IsInfinity(item.DurationSeconds) &&
                    !string.Equals(_hoveredId, item.Id, StringComparison.Ordinal))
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
            MacToastItem item = _items[i];
            if (item.IsDismissing || !item.EnterProgress.IsSettled)
                return 0.0;

            if (item.DurationSeconds > 0.0 &&
                !double.IsInfinity(item.DurationSeconds) &&
                !string.Equals(_hoveredId, item.Id, StringComparison.Ordinal))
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
        List<MacToastItem>? removed = null;

        for (int i = 0; i < _items.Count; i++)
        {
            MacToastItem item = _items[i];
            bool justBeganDismiss = false;

            if (!item.IsDismissing &&
                item.DurationSeconds > 0.0 &&
                !double.IsInfinity(item.DurationSeconds) &&
                !string.Equals(_hoveredId, item.Id, StringComparison.Ordinal))
            {
                item.RemainingSeconds = Math.Max(0.0, item.RemainingSeconds - deltaTime);
                if (item.RemainingSeconds <= 0.0)
                {
                    BeginDismiss(item);
                    justBeganDismiss = true;
                    visualDirty = true;
                }
            }

            if (!justBeganDismiss && item.EnterProgress.Step(deltaTime))
            {
                visualDirty = true;
            }

            if (item.IsDismissing && (item.EnterProgress.IsSettled || item.EnterProgress.Value <= 0.015))
            {
                removed ??= new List<MacToastItem>();
                removed.Add(item);
                visualDirty = true;
            }
        }

        if (removed != null)
        {
            for (int i = 0; i < removed.Count; i++)
            {
                MacToastItem item = removed[i];
                _items.Remove(item);

                if (string.Equals(_hoveredId, item.Id, StringComparison.Ordinal))
                {
                    _hoveredId = null;
                    Cursor = MacCursorType.Arrow;
                }

                if (string.Equals(_pressedId, item.Id, StringComparison.Ordinal))
                {
                    _pressedId = null;
                }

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

        int index = FindEntryIndexAt(e.Position);
        string? nextHover = index >= 0 ? _layoutEntries[index].Item.Id : null;

        if (!string.Equals(_hoveredId, nextHover, StringComparison.Ordinal))
        {
            _hoveredId = nextHover;
            Cursor = _hoveredId != null ? MacCursorType.Hand : MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredId != null)
        {
            _hoveredId = null;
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

        int index = FindEntryIndexAt(e.Position);
        if (index < 0)
            return;

        _pressedId = _layoutEntries[index].Item.Id;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedId == null)
            return;

        string targetId = _pressedId;
        _pressedId = null;
        e.Handled = true;

        int index = FindEntryIndexAt(e.Position);
        if (IsEnabled && index >= 0 && string.Equals(_layoutEntries[index].Item.Id, targetId, StringComparison.Ordinal))
        {
            Dismiss(targetId);
        }
        else
        {
            InvalidateVisual();
        }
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
            ToastLayoutEntry entry = _layoutEntries[i];
            DrawToastCapsule(canvas, theme, entry);
        }
    }

    private void TrimOverflowToasts()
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

    private void BeginDismiss(MacToastItem item)
    {
        if (item.IsDismissing)
            return;

        item.IsDismissing = true;
        item.RemainingSeconds = 0.0;
        item.EnterProgress.SetTarget(0.0);
        RaiseDismissedOnce(item);
    }

    private void RaiseDismissedOnce(MacToastItem item)
    {
        if (item.DismissEventRaised)
            return;

        item.DismissEventRaised = true;
        ToastDismissed?.Invoke(item);
    }

    private void RebuildLayout(MacRect bounds, MacTheme theme)
    {
        _layoutEntries.Clear();
        if (_items.Count == 0 || bounds.IsEmpty)
            return;

        MacTextStyle textStyle = CreateMessageStyle(theme, theme.LabelColor);
        float maxW = Math.Max(100f, Math.Min(_maxPillWidth, bounds.Width - 28f));
        float y = bounds.Top + _topOffset;
        int added = 0;

        // Stack newest toast at top-center, older toasts gently cascaded below
        for (int i = _items.Count - 1; i >= 0 && added < _maxVisible; i--)
        {
            MacToastItem item = _items[i];
            float rawProgress = MathHelper.Clamp((float)item.EnterProgress.Value, 0f, 1.15f);
            float clampedProgress = MathHelper.Clamp(rawProgress, 0f, 1f);

            if (item.IsDismissing && clampedProgress <= 0.005f)
                continue;

            float textW = (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(item.Message, textStyle));
            float pillW = MathHelper.Clamp(
                LeftPadding + EmblemSize + EmblemGap + textW + RightPadding + 4f,
                110f,
                maxW);

            float slideY = item.IsDismissing
                ? (1f - clampedProgress) * -12f
                : (1f - rawProgress) * -14f;

            float pillX = bounds.CenterX - pillW * 0.5f;
            MacRect pillRect = new(pillX, y + slideY, pillW, PillHeight);

            _layoutEntries.Add(new ToastLayoutEntry(item, pillRect, clampedProgress));

            float slotScale = item.IsDismissing ? clampedProgress : MathHelper.Clamp(0.45f + 0.55f * clampedProgress, 0f, 1f);
            y += (PillHeight + _spacing) * slotScale;
            added++;
        }
    }

    private int FindEntryIndexAt(MacPoint point)
    {
        for (int i = 0; i < _layoutEntries.Count; i++)
        {
            if (_layoutEntries[i].PillRect.Contains(point))
                return i;
        }

        return -1;
    }

    private void DrawToastCapsule(IMacCanvas canvas, MacTheme theme, ToastLayoutEntry entry)
    {
        MacToastItem item = entry.Item;
        float progress = entry.Progress;
        float visualAlpha = item.IsDismissing
            ? progress
            : MathHelper.Clamp(0.18f + 0.82f * progress, 0f, 1f);
        float alpha = visualAlpha * EffectiveOpacity;

        if (alpha <= 0.01f)
            return;

        bool isHovered = string.Equals(_hoveredId, item.Id, StringComparison.Ordinal);
        bool isPressed = string.Equals(_pressedId, item.Id, StringComparison.Ordinal);

        MacRect rect = isPressed ? entry.PillRect.Offset(0f, 0.75f) : entry.PillRect;
        float radiusVal = rect.Height * 0.5f;
        MacCornerRadius corner = new(radiusVal);
        MacColor severityColor = ResolveSeverityColor(item.Severity, theme);

        // Soft floating Apple capsule drop shadow
        MacBoxShadow shadow = new(
            0f,
            isPressed ? 2.5f : 6f,
            isPressed ? 10f : 18f,
            0f,
            MacColor.FromRgba(0, 0, 0, (theme.IsDark ? 0.48 : 0.17) * alpha));
        canvas.DrawShadow(rect, corner, shadow, squircle: false);

        // Frosted Liquid Glass / Sequoia vibrancy backdrop tinted delicately by severity
        MacColor baseTint = theme.OverlayGlass.TintColor;
        if (isHovered && !isPressed)
        {
            baseTint = theme.IsDark ? baseTint.Lighten(6) : baseTint.Lighten(3);
        }
        else if (isPressed)
        {
            baseTint = theme.IsDark ? baseTint.Darken(4) : baseTint.Darken(4);
        }

        MacColor tintedFill = MacColor.AlphaBlend(
            severityColor.WithOpacity(theme.IsDark ? 0.11 : 0.055),
            baseTint);

        MacColor borderColor = MacColor.AlphaBlend(
            severityColor.WithOpacity(theme.IsDark ? 0.28 : 0.20),
            theme.OverlayGlass.SpecularBorderColor);

        MacBackdropBlurStyle capsuleGlass = new(
            BlurRadius: theme.IsLiquidGlass ? 34f : 24f,
            TintColor: tintedFill.MultiplyOpacity(alpha),
            SpecularBorderColor: borderColor.MultiplyOpacity(alpha),
            BorderThickness: theme.OverlayGlass.BorderThickness,
            NoiseOpacity: theme.OverlayGlass.NoiseOpacity,
            TopSpecularHighlight: theme.OverlayGlass.TopSpecularHighlight?.MultiplyOpacity(alpha));

        canvas.DrawBackdropBlur(rect, corner, capsuleGlass, squircle: false);
        canvas.DrawRoundRect(
            rect,
            corner,
            fill: null,
            stroke: borderColor.MultiplyOpacity(alpha),
            strokeWidth: theme.IsLiquidGlass ? 1.1f : 0.9f,
            squircle: false);

        // Crisp top specular rim light across capsule crown
        if (theme.OverlayGlass.TopSpecularHighlight.HasValue)
        {
            float glintInset = Math.Min(radiusVal, rect.Width * 0.3f);
            double glintBoost = isHovered ? 1.0 : 0.85;
            canvas.DrawLine(
                new MacPoint(rect.Left + glintInset, rect.Top + 0.85f),
                new MacPoint(rect.Right - glintInset, rect.Top + 0.85f),
                theme.OverlayGlass.TopSpecularHighlight.Value.MultiplyOpacity(alpha * glintBoost),
                1.0f,
                roundCap: true);
        }

        // Severity circular emblem badge
        MacRect emblemRect = new(
            rect.Left + LeftPadding,
            rect.Top + (rect.Height - EmblemSize) * 0.5f,
            EmblemSize,
            EmblemSize);
        DrawSeverityBadge(canvas, emblemRect, item.Severity, severityColor, alpha);

        // Message text
        float textLeft = emblemRect.Right + EmblemGap;
        float textWidth = Math.Max(0f, rect.Right - RightPadding - textLeft);
        if (textWidth > 1f)
        {
            MacTextStyle textStyle = CreateMessageStyle(theme, theme.LabelColor.MultiplyOpacity(alpha));
            canvas.DrawText(item.Message, new MacRect(textLeft, rect.Top, textWidth, rect.Height), textStyle);
        }
    }

    private static void DrawSeverityBadge(
        IMacCanvas canvas,
        MacRect rect,
        MacAlertSeverity severity,
        MacColor color,
        float alpha)
    {
        canvas.DrawEllipse(
            rect,
            MacLinearGradientBrush.Vertical(
                color.Lighten(12).MultiplyOpacity(alpha),
                color.Darken(8).MultiplyOpacity(alpha)),
            stroke: MacColor.FromRgba(255, 255, 255, 0.30 * alpha),
            strokeWidth: 0.7f);

        MacColor symbolColor = MacColor.White.MultiplyOpacity(alpha);
        float cx = rect.CenterX;
        float cy = rect.CenterY;
        float r = rect.Width * 0.5f;

        switch (severity)
        {
            case MacAlertSeverity.Success:
            {
                var check = new MacVectorPath();
                check.MoveTo(cx - r * 0.42f, cy + r * 0.02f);
                check.LineTo(cx - r * 0.12f, cy + r * 0.34f);
                check.LineTo(cx + r * 0.44f, cy - r * 0.30f);
                canvas.DrawPath(check, fill: null, stroke: symbolColor, strokeWidth: 1.85f, roundCap: true);
                break;
            }

            case MacAlertSeverity.Warning:
            {
                canvas.DrawLine(
                    new MacPoint(cx, cy - r * 0.44f),
                    new MacPoint(cx, cy + r * 0.08f),
                    symbolColor,
                    1.85f,
                    roundCap: true);
                canvas.DrawEllipse(
                    new MacRect(cx - 1.1f, cy + r * 0.35f - 1.1f, 2.2f, 2.2f),
                    new MacSolidBrush(symbolColor));
                break;
            }

            case MacAlertSeverity.Error:
            {
                float d = r * 0.35f;
                canvas.DrawLine(new MacPoint(cx - d, cy - d), new MacPoint(cx + d, cy + d), symbolColor, 1.85f, roundCap: true);
                canvas.DrawLine(new MacPoint(cx + d, cy - d), new MacPoint(cx - d, cy + d), symbolColor, 1.85f, roundCap: true);
                break;
            }

            default:
            {
                canvas.DrawEllipse(
                    new MacRect(cx - 1.1f, cy - r * 0.42f - 1.1f, 2.2f, 2.2f),
                    new MacSolidBrush(symbolColor));
                canvas.DrawLine(
                    new MacPoint(cx, cy - r * 0.10f),
                    new MacPoint(cx, cy + r * 0.44f),
                    symbolColor,
                    1.85f,
                    roundCap: true);
                break;
            }
        }
    }

    private static MacColor ResolveSeverityColor(MacAlertSeverity severity, MacTheme theme) =>
        severity switch
        {
            MacAlertSeverity.Success => MacSystemColors.SystemGreen.Resolve(theme.IsDark),
            MacAlertSeverity.Warning => MacSystemColors.SystemOrange.Resolve(theme.IsDark),
            MacAlertSeverity.Error => MacSystemColors.SystemRed.Resolve(theme.IsDark),
            _ => MacSystemColors.SystemBlue.Resolve(theme.IsDark)
        };

    private static MacTextStyle CreateMessageStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Callout with
        {
            FontSize = 12.5f,
            Weight = MacFontWeight.Medium,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            WordWrap = false,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private readonly struct ToastLayoutEntry
    {
        public ToastLayoutEntry(MacToastItem item, MacRect pillRect, float progress)
        {
            Item = item;
            PillRect = pillRect;
            Progress = progress;
        }

        public MacToastItem Item { get; }
        public MacRect PillRect { get; }
        public float Progress { get; }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.StatusBar;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Toast Manager";
    }

    public override string? GetAccessibilityValue()
    {
        int activeCount = 0;
        MacToastItem? latest = null;
        for (int i = 0; i < _items.Count; i++)
        {
            if (!_items[i].IsDismissing)
            {
                activeCount++;
                latest = _items[i];
            }
        }

        if (activeCount == 0)
            return "0 toasts";

        if (latest != null && !string.IsNullOrWhiteSpace(latest.Message))
        {
            return activeCount == 1
                ? latest.Message
                : string.Format(CultureInfo.InvariantCulture, "{0} ({1} active)", latest.Message, activeCount);
        }

        return activeCount == 1
            ? "1 toast"
            : string.Format(CultureInfo.InvariantCulture, "{0} toasts", activeCount);
    }
}

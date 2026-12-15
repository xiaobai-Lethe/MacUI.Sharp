using System.Collections.ObjectModel;
using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Overlapping horizontal stack of <see cref="MacAvatar"/> elements with crisp cutout rings
/// and an automatic <c>+N</c> Apple-styled overflow pill when the group exceeds <see cref="MaxVisible"/>.
/// </summary>
public class MacAvatarGroup : MacElement
{
    private readonly AvatarCollection _avatars;
    private int _maxVisible = 4;
    private float _overlap = 10f;
    private float _avatarSize = 32f;
    private MacColor? _ringBorderColor;

    public MacAvatarGroup()
    {
        _avatars = new AvatarCollection(this);
    }

    public MacAvatarGroup(params MacAvatar[] avatars)
        : this()
    {
        if (avatars != null)
        {
            for (int i = 0; i < avatars.Length; i++)
            {
                if (avatars[i] != null)
                    _avatars.Add(avatars[i]);
            }
        }
    }

    public MacAvatarGroup(IEnumerable<MacAvatar> avatars)
        : this()
    {
        if (avatars == null)
            throw new ArgumentNullException(nameof(avatars));

        foreach (MacAvatar avatar in avatars)
        {
            if (avatar != null)
                _avatars.Add(avatar);
        }
    }

    /// <summary>
    /// Mutable collection of avatars displayed in this group. Supports both collection initializers and assignment.
    /// </summary>
    public IList<MacAvatar> Avatars
    {
        get => _avatars;
        set
        {
            _avatars.Clear();
            if (value == null)
                return;

            for (int i = 0; i < value.Count; i++)
            {
                if (value[i] != null)
                    _avatars.Add(value[i]);
            }
        }
    }

    public int MaxVisible
    {
        get => _maxVisible;
        set
        {
            int clamped = Math.Max(1, value);
            if (_maxVisible == clamped) return;
            _maxVisible = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float Overlap
    {
        get => _overlap;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_overlap, clamped)) return;
            _overlap = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float AvatarSize
    {
        get => _avatarSize;
        set
        {
            float clamped = Math.Max(16f, value);
            if (MathHelper.Approximately(_avatarSize, clamped)) return;
            _avatarSize = clamped;
            SyncAvatarMetrics();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacColor? RingBorderColor
    {
        get => _ringBorderColor;
        set
        {
            if (_ringBorderColor == value) return;
            _ringBorderColor = value;
            SyncAvatarMetrics();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Number of hidden avatars represented by the trailing <c>+N</c> overflow pill.
    /// </summary>
    public int OverflowCount => Math.Max(0, _avatars.Count - _maxVisible);

    public MacAvatarGroup AddAvatar(MacAvatar avatar)
    {
        if (avatar == null) throw new ArgumentNullException(nameof(avatar));
        _avatars.Add(avatar);
        return this;
    }

    public bool RemoveAvatar(MacAvatar avatar) => _avatars.Remove(avatar);

    public void ClearAvatars() => _avatars.Clear();

    private int VisibleCount => Math.Min(_avatars.Count, _maxVisible);

    private float ComputeStep() => Math.Max(6f, _avatarSize - Math.Min(_overlap, _avatarSize * 0.75f));

    private float MeasureOverflowPillWidth(MacTheme theme, int overflow)
    {
        if (overflow <= 0)
            return 0f;

        string label = string.Format(CultureInfo.InvariantCulture, "+{0}", overflow);
        MacTextStyle style = CreateOverflowTextStyle(theme, theme.LabelColor);
        float textW = MacTextMetrics.MeasureSingleLineWidth(label, style);
        return Math.Max(_avatarSize, (float)Math.Ceiling(textW) + 12f);
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        int visible = VisibleCount;
        int overflow = OverflowCount;

        if (visible == 0 && overflow == 0)
            return new MacSize(Padding.Horizontal, _avatarSize + Padding.Vertical);

        float step = ComputeStep();
        float totalW = 0f;

        for (int i = 0; i < visible; i++)
        {
            _avatars[i].Measure(new MacSize(_avatarSize, _avatarSize));
        }

        if (visible > 0)
        {
            totalW = _avatarSize + (visible - 1) * step;
        }

        if (overflow > 0)
        {
            float overflowW = MeasureOverflowPillWidth(theme, overflow);
            totalW = visible > 0
                ? visible * step + overflowW
                : overflowW;
        }

        float ringPad = 2f;
        return new MacSize(
            totalW + ringPad * 2f + Padding.Horizontal,
            _avatarSize + ringPad * 2f + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        int visible = VisibleCount;
        float step = ComputeStep();
        float ringPad = 2f;
        float y = inner.Y + (inner.Height - _avatarSize) * 0.5f;

        for (int i = 0; i < _avatars.Count; i++)
        {
            MacAvatar avatar = _avatars[i];
            if (i < visible)
            {
                float x = inner.X + ringPad + i * step;
                avatar.Arrange(new MacRect(x, y, _avatarSize, _avatarSize));
            }
            else
            {
                avatar.Arrange(MacRect.Empty);
            }
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        int visible = VisibleCount;

        // Render only visible avatars back-to-front so each successive avatar overlaps cleanly
        for (int i = 0; i < visible; i++)
        {
            MacAvatar avatar = _avatars[i];
            avatar.RingBorderColor = _ringBorderColor ?? (theme.IsLiquidGlass ? theme.WindowBackground : theme.CardBackground);
            avatar.RingBorderWidth = 2f;
            avatar.Render(canvas);
        }

        int overflow = OverflowCount;
        if (overflow > 0)
        {
            RenderOverflowPill(canvas, theme, visible, overflow);
        }
    }

    private void RenderOverflowPill(IMacCanvas canvas, MacTheme theme, int visible, int overflow)
    {
        MacRect inner = Bounds.Deflate(Padding);
        float step = ComputeStep();
        float ringPad = 2f;
        float pillW = MeasureOverflowPillWidth(theme, overflow);
        float pillH = _avatarSize;
        float x = inner.X + ringPad + visible * step;
        float y = inner.Y + (inner.Height - pillH) * 0.5f;

        MacRect pillRect = new(x, y, pillW, pillH);
        MacCornerRadius pillRadius = new(pillH * 0.5f);

        // Cutout ring matching stacked avatars
        MacRect cutoutRect = pillRect.Inflate(2f, 2f);
        MacColor cutoutColor = _ringBorderColor ?? (theme.IsLiquidGlass ? theme.WindowBackground : theme.CardBackground);
        canvas.DrawRoundRect(
            cutoutRect,
            new MacCornerRadius(cutoutRect.Height * 0.5f),
            new MacSolidBrush(ApplyElementOpacity(cutoutColor)),
            squircle: false);

        MacBoxShadow shadow = new(
            0f,
            1.5f,
            4f,
            0f,
            MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.36 : 0.14));
        canvas.DrawShadow(pillRect, pillRadius, shadow, squircle: false);

        MacColor fillTop = theme.IsDark
            ? MacColor.FromHex("#48484A")
            : MacColor.FromHex("#F2F2F7");
        MacColor fillBottom = theme.IsDark
            ? MacColor.FromHex("#3A3A3C")
            : MacColor.FromHex("#E5E5EA");

        canvas.DrawRoundRect(
            pillRect,
            pillRadius,
            MacLinearGradientBrush.Vertical(ApplyElementOpacity(fillTop), ApplyElementOpacity(fillBottom)),
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 0.75f,
            squircle: false);

        string label = string.Format(CultureInfo.InvariantCulture, "+{0}", overflow);
        MacTextStyle textStyle = CreateOverflowTextStyle(theme, ApplyElementOpacity(theme.LabelColor));
        canvas.DrawText(label, pillRect, textStyle);
    }

    private MacTextStyle CreateOverflowTextStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Caption2 with
        {
            FontSize = MathHelper.Clamp(_avatarSize * 0.36f, 10f, 15f),
            Weight = MacFontWeight.SemiBold,
            Color = color,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    private void SyncAvatarMetrics()
    {
        for (int i = 0; i < _avatars.Count; i++)
        {
            _avatars[i].Size = _avatarSize;
            _avatars[i].RingBorderWidth = 2f;
            if (_ringBorderColor.HasValue)
                _avatars[i].RingBorderColor = _ringBorderColor.Value;
        }
    }

    private void OnAvatarAdded(MacAvatar avatar)
    {
        avatar.Size = _avatarSize;
        avatar.RingBorderWidth = 2f;
        if (_ringBorderColor.HasValue)
            avatar.RingBorderColor = _ringBorderColor.Value;
        AddChild(avatar);
    }

    private void OnAvatarRemoved(MacAvatar avatar)
    {
        RemoveChild(avatar);
    }

    private void OnAvatarsCleared()
    {
        ClearChildren();
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Avatar Group";
    }

    public override string? GetAccessibilityValue() =>
        _avatars.Count == 1
            ? "1 avatar"
            : string.Format(CultureInfo.InvariantCulture, "{0} avatars", _avatars.Count);

    private sealed class AvatarCollection : Collection<MacAvatar>
    {
        private readonly MacAvatarGroup _owner;

        public AvatarCollection(MacAvatarGroup owner)
        {
            _owner = owner;
        }

        protected override void InsertItem(int index, MacAvatar item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            base.InsertItem(index, item);
            _owner.OnAvatarAdded(item);
        }

        protected override void SetItem(int index, MacAvatar item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            MacAvatar previous = this[index];
            base.SetItem(index, item);
            _owner.OnAvatarRemoved(previous);
            _owner.OnAvatarAdded(item);
        }

        protected override void RemoveItem(int index)
        {
            MacAvatar removed = this[index];
            base.RemoveItem(index);
            _owner.OnAvatarRemoved(removed);
        }

        protected override void ClearItems()
        {
            base.ClearItems();
            _owner.OnAvatarsCleared();
        }
    }
}

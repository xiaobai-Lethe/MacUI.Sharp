using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS search field extending <see cref="MacTextField"/> with a leading magnifying glass glyph
/// and a circular clear (<c>×</c>) pill button when text is entered.
/// </summary>
public class MacSearchField : MacTextField
{
    private bool _isClearHovered;
    private bool _useLocalizedPlaceholder;
    private string _lastSyncedLocalizedPlaceholder = string.Empty;

    public MacSearchField(string? placeholder = null)
        : base(placeholder ?? MacLocalization.Current.Get("common.search", "Search"))
    {
        _useLocalizedPlaceholder = placeholder == null;
        if (_useLocalizedPlaceholder)
            _lastSyncedLocalizedPlaceholder = base.Placeholder;
    }

    public new string Placeholder
    {
        get
        {
            SyncLocalizedPlaceholder();
            return base.Placeholder;
        }
        set
        {
            if (value is null)
            {
                _useLocalizedPlaceholder = true;
                string localized = MacLocalization.Current.Get("common.search", "Search");
                _lastSyncedLocalizedPlaceholder = localized;
                base.Placeholder = localized;
                return;
            }

            _useLocalizedPlaceholder = false;
            base.Placeholder = value;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        SyncLocalizedPlaceholder();
        base.OnRender(canvas);
    }

    private void SyncLocalizedPlaceholder()
    {
        if (!_useLocalizedPlaceholder)
            return;

        if (!string.Equals(base.Placeholder, _lastSyncedLocalizedPlaceholder, StringComparison.Ordinal))
        {
            _useLocalizedPlaceholder = false;
            return;
        }

        string localized = MacLocalization.Current.Get("common.search", "Search");
        if (!string.Equals(base.Placeholder, localized, StringComparison.Ordinal))
        {
            _lastSyncedLocalizedPlaceholder = localized;
            base.Placeholder = localized;
        }
    }

    protected override float LeadingContentInset => 20f;

    protected override float TrailingContentInset => string.IsNullOrEmpty(Text) ? 0f : 22f;

    protected override float ResolveCornerRadius(MacTheme theme) =>
        theme.IsLiquidGlass ? Bounds.Height * 0.5f : Math.Min(Bounds.Height * 0.5f, 8f);

    private MacRect GetClearButtonRect()
    {
        float size = 15f;
        return new MacRect(
            Bounds.Right - size - 7f,
            Bounds.Y + (Bounds.Height - size) * 0.5f,
            size,
            size);
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        bool overClear = !string.IsNullOrEmpty(Text) && GetClearButtonRect().Inflate(3f, 3f).Contains(e.Position);
        Cursor = overClear ? MacCursorType.Hand : MacCursorType.IBeam;
        if (_isClearHovered != overClear)
        {
            _isClearHovered = overClear;
            InvalidateVisual();
        }

        base.OnPointerMoved(e);
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_isClearHovered)
        {
            _isClearHovered = false;
            InvalidateVisual();
        }
        Cursor = MacCursorType.IBeam;
        base.OnPointerExited(e);
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button == MacPointerButton.Left &&
            IsEnabled &&
            !string.IsNullOrEmpty(Text) &&
            GetClearButtonRect().Inflate(3f, 3f).Contains(e.Position))
        {
            Text = string.Empty;
            CaretIndex = 0;
            _isClearHovered = false;
            Cursor = MacCursorType.IBeam;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        base.OnPointerPressed(e);
    }

    protected override void OnRenderDecorations(IMacCanvas canvas, MacTheme theme)
    {
        // Leading magnifying glass icon
        float iconSize = 13.5f;
        MacRect searchIconRect = new(
            Bounds.X + 8.5f,
            Bounds.Y + (Bounds.Height - iconSize) * 0.5f,
            iconSize,
            iconSize);

        MacGlyphPaths.DrawGlyph(
            canvas,
            MacIconGlyph.Search,
            searchIconRect,
            ApplyElementOpacity(theme.SecondaryLabelColor),
            1.6f);

        // Trailing circular clear (×) button when non-empty
        if (!string.IsNullOrEmpty(Text))
        {
            MacRect clearRect = GetClearButtonRect();
            MacColor pillBg = _isClearHovered
                ? theme.SecondaryLabelColor
                : theme.TertiaryLabelColor;

            canvas.DrawEllipse(clearRect, new MacSolidBrush(ApplyElementOpacity(pillBg)));

            MacColor xColor = theme.IsDark ? MacColor.FromHex("#1C1C1E") : MacColor.White;
            float cx = clearRect.CenterX;
            float cy = clearRect.CenterY;
            float d = 2.8f;
            canvas.DrawLine(new MacPoint(cx - d, cy - d), new MacPoint(cx + d, cy + d), ApplyElementOpacity(xColor), 1.4f, roundCap: true);
            canvas.DrawLine(new MacPoint(cx + d, cy - d), new MacPoint(cx - d, cy + d), ApplyElementOpacity(xColor), 1.4f, roundCap: true);
        }
    }
}

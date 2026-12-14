using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS modal alert dialog (<c>NSAlert</c>) with frosted backdrop, centered Squircle emblem,
/// bold centered title, informative body text, and stacked or side-by-side macOS action buttons.
/// </summary>
public class MacAlertDialog : MacElement
{
    private string? _customTitle;
    private string _message;
    private MacIconGlyph _icon = MacIconGlyph.Sparkles;
    private MacColor? _iconTint;
    private bool _stackedButtons = true;
    private bool _useLocalizedPrimaryDefault;
    private string _lastSyncedPrimaryText = string.Empty;
    private bool _dismissedRaised;

    private MacPushButton? _primaryButton;
    private MacPushButton? _secondaryButton;
    private MacPushButton? _destructiveButton;

    public event Action? PrimaryClicked;
    public event Action? SecondaryClicked;
    public event Action? DestructiveClicked;
    public event Action? Dismissed;

    public MacAlertDialog(
        string? title = null,
        string message = "",
        string? primaryButtonText = null,
        string? secondaryButtonText = null,
        string? destructiveButtonText = null,
        MacIconGlyph icon = MacIconGlyph.Sparkles)
    {
        _customTitle = title;
        _message = message ?? string.Empty;
        _icon = icon;
        Width = 310f;
        Padding = new MacThickness(20f, 22f, 20f, 18f);

        bool useLocalizedPrimary = primaryButtonText == null;
        string? effectivePrimary = useLocalizedPrimary
            ? MacLocalization.Current.Get("common.ok", "OK")
            : primaryButtonText;

        SetButtonsInternal(effectivePrimary, secondaryButtonText, destructiveButtonText, useLocalizedPrimary);
    }

    public string Title
    {
        get => _customTitle ?? MacLocalization.Current.Get("common.alert", "Alert");
        set
        {
            _customTitle = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string Message
    {
        get => _message;
        set
        {
            _message = value ?? string.Empty;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacIconGlyph Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            InvalidateVisual();
        }
    }

    public MacColor? IconTint
    {
        get => _iconTint;
        set
        {
            _iconTint = value;
            InvalidateVisual();
        }
    }

    public bool StackedButtons
    {
        get => _stackedButtons;
        set
        {
            if (_stackedButtons == value) return;
            _stackedButtons = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacPushButton? PrimaryButton
    {
        get
        {
            SyncLocalizedPrimaryButton();
            return _primaryButton;
        }
    }

    public MacPushButton? SecondaryButton => _secondaryButton;
    public MacPushButton? DestructiveButton => _destructiveButton;

    public string? PrimaryButtonText
    {
        get
        {
            SyncLocalizedPrimaryButton();
            return _primaryButton?.Text;
        }
        set => SetButtons(value, _secondaryButton?.Text, _destructiveButton?.Text);
    }

    public string? SecondaryButtonText
    {
        get => _secondaryButton?.Text;
        set => SetButtonsInternal(
            _useLocalizedPrimaryDefault ? MacLocalization.Current.Get("common.ok", "OK") : _primaryButton?.Text,
            value,
            _destructiveButton?.Text,
            preserveLocalizedPrimary: _useLocalizedPrimaryDefault);
    }

    public string? DestructiveButtonText
    {
        get => _destructiveButton?.Text;
        set => SetButtonsInternal(
            _useLocalizedPrimaryDefault ? MacLocalization.Current.Get("common.ok", "OK") : _primaryButton?.Text,
            _secondaryButton?.Text,
            value,
            preserveLocalizedPrimary: _useLocalizedPrimaryDefault);
    }

    public void SetButtons(string? primaryText, string? secondaryText = null, string? destructiveText = null)
    {
        SetButtonsInternal(primaryText, secondaryText, destructiveText, preserveLocalizedPrimary: false);
    }

    private void SetButtonsInternal(string? primaryText, string? secondaryText, string? destructiveText, bool preserveLocalizedPrimary)
    {
        ClearChildren();
        _primaryButton = null;
        _secondaryButton = null;
        _destructiveButton = null;
        _useLocalizedPrimaryDefault = false;
        _lastSyncedPrimaryText = string.Empty;
        _dismissedRaised = false;

        if (!string.IsNullOrWhiteSpace(primaryText))
        {
            _primaryButton = new MacPushButton(primaryText!, MacButtonVariant.Primary, ControlSize.Regular)
            {
                Height = 28f
            };
            _primaryButton.Clicked += () =>
            {
                PrimaryClicked?.Invoke();
                RaiseDismissedOnce();
            };
            AddChild(_primaryButton);

            if (preserveLocalizedPrimary)
            {
                _useLocalizedPrimaryDefault = true;
                _lastSyncedPrimaryText = _primaryButton.Text;
            }
        }

        if (!string.IsNullOrWhiteSpace(destructiveText))
        {
            _destructiveButton = new MacPushButton(destructiveText!, MacButtonVariant.Destructive, ControlSize.Regular)
            {
                Height = 28f
            };
            _destructiveButton.Clicked += () =>
            {
                DestructiveClicked?.Invoke();
                RaiseDismissedOnce();
            };
            AddChild(_destructiveButton);
        }

        if (!string.IsNullOrWhiteSpace(secondaryText))
        {
            _secondaryButton = new MacPushButton(secondaryText!, MacButtonVariant.Secondary, ControlSize.Regular)
            {
                Height = 28f
            };
            _secondaryButton.Clicked += () =>
            {
                SecondaryClicked?.Invoke();
                RaiseDismissedOnce();
            };
            AddChild(_secondaryButton);
        }

        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Requests dismissal of this alert dialog, guaranteeing <see cref="Dismissed"/> is raised at most once per presentation.
    /// </summary>
    public void RequestDismiss()
    {
        RaiseDismissedOnce();
    }

    /// <summary>
    /// Dismisses this alert dialog in response to an Escape / cancel request, invoking the secondary button
    /// when available and guaranteeing <see cref="Dismissed"/> is raised at most once per presentation.
    /// </summary>
    public void TriggerEscapeDismiss()
    {
        if (_dismissedRaised)
            return;

        if (_secondaryButton != null && _secondaryButton.IsEffectivelyEnabled)
        {
            _secondaryButton.Click();
            RaiseDismissedOnce();
            return;
        }

        RaiseDismissedOnce();
    }

    internal void ResetDismissState()
    {
        _dismissedRaised = false;
    }

    private void RaiseDismissedOnce()
    {
        if (_dismissedRaised)
            return;

        _dismissedRaised = true;
        Dismissed?.Invoke();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEffectivelyEnabled)
            return;

        if (e.Key == MacKey.Enter)
        {
            if (_primaryButton != null && _primaryButton.IsEffectivelyEnabled)
            {
                e.Handled = true;
                _primaryButton.Click();
                RaiseDismissedOnce();
            }

            return;
        }

        if (e.Key == MacKey.Escape)
        {
            e.Handled = true;
            TriggerEscapeDismiss();
        }
    }

    private void SyncLocalizedPrimaryButton()
    {
        if (!_useLocalizedPrimaryDefault || _primaryButton == null)
            return;

        if (!string.Equals(_primaryButton.Text, _lastSyncedPrimaryText, StringComparison.Ordinal))
        {
            _useLocalizedPrimaryDefault = false;
            return;
        }

        string localized = MacLocalization.Current.Get("common.ok", "OK");
        if (!string.Equals(_primaryButton.Text, localized, StringComparison.Ordinal))
        {
            _lastSyncedPrimaryText = localized;
            _primaryButton.Text = localized;
        }
    }

    private List<MacPushButton> GetActiveButtons()
    {
        SyncLocalizedPrimaryButton();
        var list = new List<MacPushButton>(3);
        if (_primaryButton != null) list.Add(_primaryButton);
        if (_destructiveButton != null) list.Add(_destructiveButton);
        if (_secondaryButton != null) list.Add(_secondaryButton);
        return list;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        SyncLocalizedPrimaryButton();
        MacTheme theme = EffectiveTheme;
        float dialogW = Width ?? 310f;
        float innerW = Math.Max(120f, dialogW - Padding.Horizontal);

        float contentH = 56f + 14f; // 56px emblem + spacing

        string title = Title;
        MacTextStyle titleStyle = theme.Typography.Headline with
        {
            FontSize = 14f,
            Weight = MacFontWeight.Bold,
            WordWrap = true
        };
        contentH += MacTextMetrics.Measure(title, titleStyle, innerW).Height + 8f;

        if (!string.IsNullOrWhiteSpace(_message))
        {
            MacTextStyle msgStyle = theme.Typography.Subheadline with
            {
                FontSize = 12f,
                LineHeight = 16.5f,
                WordWrap = true
            };
            contentH += MacTextMetrics.Measure(_message, msgStyle, innerW).Height + 18f;
        }
        else
        {
            contentH += 10f;
        }

        List<MacPushButton> buttons = GetActiveButtons();
        for (int i = 0; i < buttons.Count; i++)
            buttons[i].Measure(new MacSize(innerW, 28f));

        if (buttons.Count > 0)
        {
            if (_stackedButtons || buttons.Count > 2)
                contentH += buttons.Count * 28f + (buttons.Count - 1) * 8f;
            else
                contentH += 28f;
        }

        return new MacSize(dialogW, contentH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        List<MacPushButton> buttons = GetActiveButtons();
        if (buttons.Count == 0)
            return;

        if (_stackedButtons || buttons.Count > 2)
        {
            float totalBtnH = buttons.Count * 28f + (buttons.Count - 1) * 8f;
            float y = inner.Bottom - totalBtnH;
            for (int i = 0; i < buttons.Count; i++)
            {
                buttons[i].Arrange(new MacRect(inner.X, y, inner.Width, 28f));
                y += 36f;
            }
        }
        else if (buttons.Count == 2)
        {
            // macOS side-by-side: secondary on left, primary on right
            float gap = 10f;
            float btnW = (inner.Width - gap) * 0.5f;
            float y = inner.Bottom - 28f;
            buttons[1].Arrange(new MacRect(inner.X, y, btnW, 28f));
            buttons[0].Arrange(new MacRect(inner.X + btnW + gap, y, btnW, 28f));
        }
        else
        {
            buttons[0].Arrange(new MacRect(inner.X, inner.Bottom - 28f, inner.Width, 28f));
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        SyncLocalizedPrimaryButton();
        MacTheme theme = EffectiveTheme;
        float radius = theme.IsLiquidGlass ? 22f : 14f;
        MacCornerRadius corner = new(radius);

        // Multi-layer floating alert shadow + frosted backdrop
        canvas.DrawShadow(Bounds, corner, theme.PopupShadow, squircle: true);
        canvas.DrawBackdropBlur(Bounds, corner, theme.OverlayGlass, squircle: true);
        canvas.DrawRoundRect(
            Bounds,
            corner,
            fill: null,
            stroke: ApplyElementOpacity(theme.OverlayGlass.SpecularBorderColor),
            strokeWidth: theme.OverlayGlass.BorderThickness,
            squircle: true);

        // Specular top glass glint
        if (theme.OverlayGlass.TopSpecularHighlight.HasValue)
        {
            float inset = Math.Min(radius, Bounds.Width * 0.25f);
            canvas.DrawLine(
                new MacPoint(Bounds.Left + inset, Bounds.Top + 0.85f),
                new MacPoint(Bounds.Right - inset, Bounds.Top + 0.85f),
                ApplyElementOpacity(theme.OverlayGlass.TopSpecularHighlight.Value),
                1.1f,
                roundCap: true);
        }

        MacRect inner = Bounds.Deflate(Padding);

        // Centered macOS Squircle App Emblem (56x56)
        float emblemSize = 56f;
        MacRect emblemRect = new(inner.CenterX - emblemSize * 0.5f, inner.Y, emblemSize, emblemSize);
        MacCornerRadius emblemRadius = new(14f);
        MacColor emblemAccent = _iconTint ?? theme.AccentColor;

        canvas.DrawShadow(
            emblemRect,
            emblemRadius,
            new MacBoxShadow(0f, 4f, 12f, 0f, emblemAccent.WithOpacity(0.32)),
            squircle: true);

        canvas.DrawRoundRect(
            emblemRect,
            emblemRadius,
            MacLinearGradientBrush.Vertical(
                ApplyElementOpacity(emblemAccent.Lighten(14)),
                ApplyElementOpacity(emblemAccent.Darken(10))),
            stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.35)),
            strokeWidth: 1f,
            squircle: true);

        if (_icon != MacIconGlyph.None)
        {
            MacRect glyphRect = emblemRect.Deflate(14f);
            MacGlyphPaths.DrawGlyph(canvas, _icon, glyphRect, ApplyElementOpacity(MacColor.White), 2.1f);
        }

        // Bold centered alert title
        float y = emblemRect.Bottom + 14f;
        MacTextStyle titleStyle = theme.Typography.GetStyle(
            MacTypographyRole.Headline,
            ApplyElementOpacity(theme.LabelColor),
            MacTextAlignment.Center) with
        {
            FontSize = 14f,
            Weight = MacFontWeight.Bold,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };
        string title = Title;
        float titleH = MacTextMetrics.Measure(title, titleStyle, inner.Width).Height;
        canvas.DrawText(title, new MacRect(inner.X, y, inner.Width, titleH + 4f), titleStyle);
        y += titleH + 8f;

        // Centered informative body text
        if (!string.IsNullOrWhiteSpace(_message))
        {
            MacTextStyle msgStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 12f,
                LineHeight = 16.5f,
                VerticalAlignment = MacVerticalAlignment.Top,
                WordWrap = true,
                Trimming = MacTextTrimming.None
            };

            float msgH = MacTextMetrics.Measure(_message, msgStyle, inner.Width).Height;
            canvas.DrawText(_message, new MacRect(inner.X, y, inner.Width, msgH + 6f), msgStyle);
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Dialog;

    public override string GetAccessibilityName() =>
        !string.IsNullOrEmpty(AccessibilityName) ? AccessibilityName! : Title;

    public override string? GetAccessibilityValue() => _message;
}

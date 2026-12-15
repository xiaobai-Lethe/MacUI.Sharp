using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Centered Apple macOS status result view displaying a luminous semantic severity emblem
/// (success checkmark, info, warning, or error), stacked title and subtitle, and pill action buttons.
/// </summary>
public class MacResultView : MacElement
{
    private const float EmblemSize = 68f;
    private const float HaloSize = 86f;
    private const float MaxCopyWidth = 380f;
    private const float ButtonGap = 10f;
    private const float ButtonHeight = 30f;

    private MacAlertSeverity _severity = MacAlertSeverity.Success;
    private string _title;
    private string _subtitle;
    private string? _primaryActionText;
    private string? _secondaryActionText;

    private MacPushButton? _primaryButton;
    private MacPushButton? _secondaryButton;

    public event Action? PrimaryClicked;
    public event Action? SecondaryClicked;

    public MacResultView(
        MacAlertSeverity severity = MacAlertSeverity.Success,
        string title = "",
        string subtitle = "",
        string? primaryActionText = null,
        string? secondaryActionText = null)
    {
        _severity = severity;
        _title = title ?? string.Empty;
        _subtitle = subtitle ?? string.Empty;
        Padding = new MacThickness(28f, 36f);

        _primaryActionText = string.IsNullOrWhiteSpace(primaryActionText) ? null : primaryActionText!.Trim();
        _secondaryActionText = string.IsNullOrWhiteSpace(secondaryActionText) ? null : secondaryActionText!.Trim();
        RebuildButtons();
    }

    public MacAlertSeverity Severity
    {
        get => _severity;
        set
        {
            if (_severity == value) return;
            _severity = value;
            InvalidateVisual();
        }
    }

    public string Title
    {
        get => _title;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_title, next, StringComparison.Ordinal)) return;
            _title = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string Subtitle
    {
        get => _subtitle;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_subtitle, next, StringComparison.Ordinal)) return;
            _subtitle = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string? PrimaryActionText
    {
        get => _primaryActionText;
        set
        {
            string? next = string.IsNullOrWhiteSpace(value) ? null : value!.Trim();
            if (string.Equals(_primaryActionText, next, StringComparison.Ordinal)) return;
            _primaryActionText = next;
            RebuildButtons();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string? SecondaryActionText
    {
        get => _secondaryActionText;
        set
        {
            string? next = string.IsNullOrWhiteSpace(value) ? null : value!.Trim();
            if (string.Equals(_secondaryActionText, next, StringComparison.Ordinal)) return;
            _secondaryActionText = next;
            RebuildButtons();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacPushButton? PrimaryButton => _primaryButton;
    public MacPushButton? SecondaryButton => _secondaryButton;

    private void RebuildButtons()
    {
        ClearChildren();
        _primaryButton = null;
        _secondaryButton = null;

        if (!string.IsNullOrEmpty(_secondaryActionText))
        {
            _secondaryButton = new MacPushButton(_secondaryActionText!, MacButtonVariant.Secondary, ControlSize.Regular)
            {
                Height = ButtonHeight
            };
            _secondaryButton.Clicked += () => SecondaryClicked?.Invoke();
            AddChild(_secondaryButton);
        }

        if (!string.IsNullOrEmpty(_primaryActionText))
        {
            _primaryButton = new MacPushButton(_primaryActionText!, MacButtonVariant.Primary, ControlSize.Regular)
            {
                Height = ButtonHeight
            };
            _primaryButton.Clicked += () => PrimaryClicked?.Invoke();
            AddChild(_primaryButton);
        }
    }

    private float ComputeStackHeight(MacTheme theme, float copyWidth, out float titleH, out float subH)
    {
        float h = HaloSize + 18f;

        bool hasTitle = !string.IsNullOrWhiteSpace(_title);
        bool hasSub = !string.IsNullOrWhiteSpace(_subtitle);
        bool hasButtons = _primaryButton != null || _secondaryButton != null;

        titleH = 0f;
        if (hasTitle)
        {
            titleH = MacTextMetrics.Measure(_title, CreateTitleStyle(theme, theme.LabelColor), copyWidth).Height;
            h += titleH;
            if (hasSub) h += 8f;
            else if (hasButtons) h += 22f;
        }

        subH = 0f;
        if (hasSub)
        {
            subH = MacTextMetrics.Measure(_subtitle, CreateSubtitleStyle(theme, theme.SecondaryLabelColor), copyWidth).Height;
            h += subH;
            if (hasButtons) h += 22f;
        }

        if (hasButtons)
        {
            h += ButtonHeight;
        }

        return h;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float availW = float.IsInfinity(availableSize.Width) ? 420f : availableSize.Width;
        float innerW = Math.Max(140f, availW - Padding.Horizontal);
        float copyW = Math.Min(innerW, MaxCopyWidth);

        if (_secondaryButton != null && _secondaryButton.IsVisible)
            _secondaryButton.Measure(new MacSize(copyW, ButtonHeight));
        if (_primaryButton != null && _primaryButton.IsVisible)
            _primaryButton.Measure(new MacSize(copyW, ButtonHeight));

        float contentH = ComputeStackHeight(theme, copyW, out _, out _);
        return new MacSize(availW, contentH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        if (_primaryButton == null && _secondaryButton == null)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect inner = bounds.Deflate(Padding);
        float copyW = Math.Min(inner.Width, MaxCopyWidth);
        float stackH = ComputeStackHeight(theme, copyW, out _, out _);
        float startY = inner.Y + Math.Max(0f, (inner.Height - stackH) * 0.5f);
        float btnY = startY + stackH - ButtonHeight;

        bool hasPrimary = _primaryButton != null && _primaryButton.IsVisible;
        bool hasSecondary = _secondaryButton != null && _secondaryButton.IsVisible;

        if (hasPrimary && hasSecondary)
        {
            float secW = Math.Max(92f, _secondaryButton!.DesiredSize.Width);
            float priW = Math.Max(92f, _primaryButton!.DesiredSize.Width);
            float totalW = secW + ButtonGap + priW;

            if (totalW > inner.Width)
            {
                float halfW = Math.Max(60f, (inner.Width - ButtonGap) * 0.5f);
                secW = halfW;
                priW = halfW;
                totalW = secW + ButtonGap + priW;
            }

            // macOS HIG order: secondary left, primary right
            float x = inner.CenterX - totalW * 0.5f;
            _secondaryButton.Arrange(new MacRect(x, btnY, secW, ButtonHeight));
            _primaryButton.Arrange(new MacRect(x + secW + ButtonGap, btnY, priW, ButtonHeight));
        }
        else if (hasPrimary)
        {
            float priW = Math.Min(Math.Max(108f, _primaryButton!.DesiredSize.Width), inner.Width);
            _primaryButton.Arrange(new MacRect(inner.CenterX - priW * 0.5f, btnY, priW, ButtonHeight));
        }
        else if (hasSecondary)
        {
            float secW = Math.Min(Math.Max(108f, _secondaryButton!.DesiredSize.Width), inner.Width);
            _secondaryButton.Arrange(new MacRect(inner.CenterX - secW * 0.5f, btnY, secW, ButtonHeight));
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        float copyW = Math.Min(inner.Width, MaxCopyWidth);
        float stackH = ComputeStackHeight(theme, copyW, out float titleH, out float subH);
        float y = inner.Y + Math.Max(0f, (inner.Height - stackH) * 0.5f);

        MacColor severityColor = ResolveSeverityColor(theme);

        // Luminous outer halo ring + elevated gradient circular emblem
        MacRect haloRect = new(inner.CenterX - HaloSize * 0.5f, y, HaloSize, HaloSize);
        MacRect emblemRect = new(
            haloRect.CenterX - EmblemSize * 0.5f,
            haloRect.CenterY - EmblemSize * 0.5f,
            EmblemSize,
            EmblemSize);

        canvas.DrawEllipse(
            haloRect,
            new MacSolidBrush(ApplyElementOpacity(severityColor.WithOpacity(theme.IsDark ? 0.16 : 0.11))),
            stroke: ApplyElementOpacity(severityColor.WithOpacity(theme.IsDark ? 0.24 : 0.16)),
            strokeWidth: 1f);

        canvas.DrawShadow(
            emblemRect,
            new MacCornerRadius(EmblemSize * 0.5f),
            new MacBoxShadow(0f, 6f, 18f, 0f, severityColor.WithOpacity(theme.IsDark ? 0.44 : 0.32)),
            squircle: false);

        canvas.DrawEllipse(
            emblemRect,
            MacLinearGradientBrush.Vertical(
                ApplyElementOpacity(severityColor.Lighten(14)),
                ApplyElementOpacity(severityColor.Darken(10))),
            stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.36)),
            strokeWidth: 1.1f);

        // Crisp inner top specular rim
        MacRect innerRim = emblemRect.Deflate(1.5f);
        if (!innerRim.IsEmpty)
        {
            canvas.DrawEllipse(
                innerRim,
                fill: null,
                stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.22)),
                strokeWidth: 0.9f);
        }

        DrawLargeSeveritySymbol(canvas, emblemRect);

        y += HaloSize + 18f;
        float copyX = inner.CenterX - copyW * 0.5f;

        if (!string.IsNullOrWhiteSpace(_title))
        {
            MacTextStyle titleStyle = CreateTitleStyle(theme, ApplyElementOpacity(theme.LabelColor));
            canvas.DrawText(_title, new MacRect(copyX, y, copyW, titleH + 4f), titleStyle);
            y += titleH + 8f;
        }

        if (!string.IsNullOrWhiteSpace(_subtitle))
        {
            MacTextStyle subStyle = CreateSubtitleStyle(theme, ApplyElementOpacity(theme.SecondaryLabelColor));
            canvas.DrawText(_subtitle, new MacRect(copyX, y, copyW, subH + 6f), subStyle);
        }
    }

    private void DrawLargeSeveritySymbol(IMacCanvas canvas, MacRect rect)
    {
        MacColor white = ApplyElementOpacity(MacColor.White);
        float cx = rect.CenterX;
        float cy = rect.CenterY;
        float r = rect.Width * 0.5f;

        switch (_severity)
        {
            case MacAlertSeverity.Success:
            {
                var check = new MacVectorPath();
                check.MoveTo(cx - r * 0.40f, cy + r * 0.03f);
                check.LineTo(cx - r * 0.11f, cy + r * 0.32f);
                check.LineTo(cx + r * 0.42f, cy - r * 0.28f);
                canvas.DrawPath(check, fill: null, stroke: white, strokeWidth: 4.2f, roundCap: true);
                break;
            }

            case MacAlertSeverity.Warning:
            {
                canvas.DrawLine(
                    new MacPoint(cx, cy - r * 0.40f),
                    new MacPoint(cx, cy + r * 0.08f),
                    white,
                    4.4f,
                    roundCap: true);
                canvas.DrawEllipse(
                    new MacRect(cx - 2.7f, cy + r * 0.34f - 2.7f, 5.4f, 5.4f),
                    new MacSolidBrush(white));
                break;
            }

            case MacAlertSeverity.Error:
            {
                float d = r * 0.32f;
                canvas.DrawLine(new MacPoint(cx - d, cy - d), new MacPoint(cx + d, cy + d), white, 4.2f, roundCap: true);
                canvas.DrawLine(new MacPoint(cx + d, cy - d), new MacPoint(cx - d, cy + d), white, 4.2f, roundCap: true);
                break;
            }

            default: // Info
            {
                canvas.DrawEllipse(
                    new MacRect(cx - 2.7f, cy - r * 0.38f - 2.7f, 5.4f, 5.4f),
                    new MacSolidBrush(white));
                canvas.DrawLine(
                    new MacPoint(cx, cy - r * 0.08f),
                    new MacPoint(cx, cy + r * 0.40f),
                    white,
                    4.4f,
                    roundCap: true);
                break;
            }
        }
    }

    private MacColor ResolveSeverityColor(MacTheme theme) =>
        _severity switch
        {
            MacAlertSeverity.Success => MacSystemColors.SystemGreen.Resolve(theme.IsDark),
            MacAlertSeverity.Warning => MacSystemColors.SystemOrange.Resolve(theme.IsDark),
            MacAlertSeverity.Error => MacSystemColors.SystemRed.Resolve(theme.IsDark),
            _ => MacSystemColors.SystemBlue.Resolve(theme.IsDark)
        };

    private static MacTextStyle CreateTitleStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Title2 with
        {
            FontSize = 18f,
            Weight = MacFontWeight.Bold,
            LineHeight = 23f,
            Color = color,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };

    private static MacTextStyle CreateSubtitleStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Body with
        {
            FontSize = 13f,
            Weight = MacFontWeight.Regular,
            LineHeight = 18.5f,
            Color = color,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_title))
            return _title;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Result View";
    }

    public override string? GetAccessibilityValue() =>
        !string.IsNullOrWhiteSpace(_subtitle)
            ? string.Concat(_severity.ToString(), ": ", _subtitle)
            : _severity.ToString();
}

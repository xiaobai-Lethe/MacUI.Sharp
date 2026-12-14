using System.Windows.Input;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS hyperlink button styled in HIG Link Blue (<c>#0068DA</c> Light /
/// <c>#419CFF</c> Dark), displaying an optically measured hover underline, visited link coloring,
/// hand cursor, focus halo, and keyboard activation.
/// </summary>
public class MacHyperlinkButton : MacElement
{
    private static readonly Action<MacElement, MacWeakCommandSubscription> s_onCommandCanExecuteChanged =
        static (element, subscription) => ((MacHyperlinkButton)element).OnCommandCanExecuteChanged(subscription);

    private static readonly MacColor VisitedLightColor = MacColor.FromHex("#6E32C9");
    private static readonly MacColor VisitedDarkColor = MacColor.FromHex("#B580FF");

    private string _text;
    private string? _uri;
    private bool _showUnderlineOnHover = true;
    private bool _alwaysShowUnderline;
    private bool _isVisited;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private bool _pressedInside;
    private ICommand? _command;
    private object? _commandParameter;
    private MacWeakCommandSubscription? _commandSubscription;

    public event Action<string?>? Navigated;

    public MacHyperlinkButton(
        string text = "",
        string? uri = null,
        bool showUnderlineOnHover = true)
    {
        _text = text ?? string.Empty;
        _uri = uri;
        _showUnderlineOnHover = showUnderlineOnHover;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public string Text
    {
        get => _text;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_text, next, StringComparison.Ordinal)) return;
            _text = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string? Uri
    {
        get => _uri;
        set
        {
            if (string.Equals(_uri, value, StringComparison.Ordinal)) return;
            _uri = value;
            if (string.IsNullOrEmpty(_text))
                InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool ShowUnderlineOnHover
    {
        get => _showUnderlineOnHover;
        set
        {
            if (_showUnderlineOnHover == value) return;
            _showUnderlineOnHover = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, keeps the underline visible even when the pointer is not hovering.
    /// </summary>
    public bool AlwaysShowUnderline
    {
        get => _alwaysShowUnderline;
        set
        {
            if (_alwaysShowUnderline == value) return;
            _alwaysShowUnderline = value;
            InvalidateVisual();
        }
    }

    public bool IsVisited
    {
        get => _isVisited;
        set
        {
            if (_isVisited == value) return;
            _isVisited = value;
            InvalidateVisual();
        }
    }

    public Theme.ControlSize ControlSize
    {
        get => _controlSize;
        set
        {
            if (_controlSize == value) return;
            _controlSize = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional <see cref="ICommand"/> invoked when the hyperlink is clicked or activated via keyboard.
    /// Automatically synchronizes <see cref="MacElement.IsEnabled"/> with <see cref="ICommand.CanExecute"/>
    /// via a leak-free weak <see cref="ICommand.CanExecuteChanged"/> listener and detaches immediately when
    /// removed from the visual tree.
    /// </summary>
    public ICommand? Command
    {
        get => _command;
        set
        {
            if (ReferenceEquals(_command, value))
                return;

            DetachCommandSubscription();
            _command = value;
            if (_command != null)
            {
                AttachCommandSubscription();
                SyncCommandCanExecute();
            }
        }
    }

    /// <summary>
    /// Optional parameter passed to <see cref="Command"/> during <see cref="ICommand.CanExecute"/> and <see cref="ICommand.Execute"/>.
    /// </summary>
    public object? CommandParameter
    {
        get => _commandParameter;
        set
        {
            if (Equals(_commandParameter, value))
                return;

            _commandParameter = value;
            SyncCommandCanExecute();
        }
    }

    /// <summary>
    /// Marks the link as visited, raises <see cref="Navigated"/> with <see cref="Uri"/>, and invokes <see cref="Command"/> when enabled.
    /// </summary>
    public void Click()
    {
        if (!IsEnabled)
            return;

        IsVisited = true;
        Navigated?.Invoke(_uri);
        ExecuteCommand();
    }

    protected override void OnAttachedToVisualTree()
    {
        base.OnAttachedToVisualTree();
        if (_command != null)
        {
            AttachCommandSubscription();
            SyncCommandCanExecute();
        }
    }

    protected override void OnDetachedFromVisualTree()
    {
        DetachCommandSubscription();
        base.OnDetachedFromVisualTree();
    }

    private void AttachCommandSubscription()
    {
        if (_command == null || _commandSubscription != null)
            return;

        _commandSubscription = new MacWeakCommandSubscription(this, _command, s_onCommandCanExecuteChanged);
    }

    private void DetachCommandSubscription()
    {
        MacWeakCommandSubscription? subscription = _commandSubscription;
        if (subscription == null)
            return;

        _commandSubscription = null;
        subscription.Detach();
    }

    private void OnCommandCanExecuteChanged(MacWeakCommandSubscription subscription)
    {
        if (!ReferenceEquals(_commandSubscription, subscription))
            return;

        SyncCommandCanExecute();
    }

    private void SyncCommandCanExecute()
    {
        ICommand? command = _command;
        if (command != null)
            IsEnabled = command.CanExecute(_commandParameter);
    }

    private void ExecuteCommand()
    {
        ICommand? command = _command;
        if (command == null)
            return;

        object? parameter = _commandParameter;
        if (command.CanExecute(parameter))
            command.Execute(parameter);
    }

    public override void OnPointerCaptureLost()
    {
        if (_pressedInside)
        {
            _pressedInside = false;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        _pressedInside = true;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_pressedInside)
            return;

        _pressedInside = false;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && Bounds.Contains(e.Position))
            Click();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (e.Key == MacKey.Space || e.Key == MacKey.Enter)
        {
            e.Handled = true;
            Click();
        }
    }

    private string GetDisplayText() => !string.IsNullOrEmpty(_text) ? _text : (_uri ?? string.Empty);

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        string display = GetDisplayText();
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        MacTextStyle style = EffectiveTheme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = MacFontWeight.Regular
        };

        float textW = MacTextMetrics.MeasureSingleLineWidth(display, style);
        float height = Math.Max(20f, fontSize * 1.55f);
        return new MacSize(Math.Max(16f, textW + 8f) + Padding.Horizontal, height + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        string display = GetDisplayText();
        if (string.IsNullOrEmpty(display))
            return;

        MacTheme theme = EffectiveTheme;
        bool pressed = IsPressed || _pressedInside;
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);

        MacColor baseColor = _isVisited
            ? (theme.IsDark ? VisitedDarkColor : VisitedLightColor)
            : theme.LinkColor; // Authentic #0068DA (Light) / #419CFF (Dark)

        MacColor linkColor = pressed
            ? (theme.IsDark ? baseColor.Darken(14) : baseColor.Darken(18))
            : IsHovered
                ? (theme.IsDark ? baseColor.Lighten(10) : baseColor.Darken(6))
                : baseColor;

        MacColor effectiveColor = ApplyElementOpacity(linkColor);

        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            inner = Bounds;

        MacTextStyle style = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = MacFontWeight.Regular,
            Color = effectiveColor,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        MacSize measured = canvas.MeasureText(display, style);
        float maxTextW = Math.Max(0f, inner.Width - 4f);
        float renderedW = Math.Min(maxTextW, measured.Width);
        bool fitsWithoutTrim = measured.Width <= maxTextW + 0.5f;

        float textX = inner.X + Math.Max(0f, (inner.Width - renderedW) * 0.5f);
        MacRect textRect = new(
            textX,
            inner.Y,
            Math.Max(0f, fitsWithoutTrim ? measured.Width + 2f : maxTextW),
            inner.Height);

        if (IsFocused && IsEnabled && ShowFocusRing)
        {
            MacRect focusRect = new(
                textX - 4f,
                inner.Y + Math.Max(0f, (inner.Height - measured.Height) * 0.5f) - 2f,
                renderedW + 8f,
                Math.Min(inner.Height + 4f, measured.Height + 4f));

            canvas.DrawRoundRect(
                focusRect,
                new MacCornerRadius(5f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 2.5f,
                squircle: true);
        }

        canvas.DrawText(
            display,
            textRect,
            style with
            {
                Trimming = fitsWithoutTrim ? MacTextTrimming.None : MacTextTrimming.CharacterEllipsis
            });

        bool shouldUnderline = _alwaysShowUnderline || (_showUnderlineOnHover && (IsHovered || IsFocused || pressed));
        if (shouldUnderline && renderedW > 1f)
        {
            float underlineY = inner.CenterY + (fontSize * 0.52f) + 1.25f;
            underlineY = Math.Min(inner.Bottom - 0.75f, underlineY);

            canvas.DrawLine(
                new MacPoint(textX, underlineY),
                new MacPoint(textX + renderedW, underlineY),
                effectiveColor,
                strokeWidth: 1f,
                roundCap: true);
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Link;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        string display = GetDisplayText();
        return !string.IsNullOrEmpty(display) ? display : (Name ?? string.Empty);
    }

    public override string? GetAccessibilityValue() => _uri;
}

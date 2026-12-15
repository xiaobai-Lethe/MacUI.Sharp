using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Lightweight managed macOS floating popup container hosted in a <see cref="MacPopupLayer"/>.
/// Renders an authentic Sequoia / Tahoe Liquid Glass frosted vibrancy surface with Squircle corners,
/// multi-layer elevation shadow, specular top rim highlight, and automatic light-dismiss and Escape closing.
/// </summary>
public class MacPopup : MacElement
{
    private MacElement? _content;
    private MacRect _anchor = MacRect.Empty;
    private MacPopupPlacement _placement = MacPopupPlacement.BottomStart;
    private float _offset = 6f;
    private bool _lightDismiss = true;
    private bool _closeOnEscape = true;
    private bool _showShadow = true;
    private float? _cornerRadius;

    private MacPopupLayer? _hostLayer;
    private MacPopupEntry? _activeEntry;
    private bool _isOpen;

    /// <summary>
    /// Raised immediately after this popup opens in a <see cref="MacPopupLayer"/>.
    /// </summary>
    public event Action? Opened;

    /// <summary>
    /// Raised immediately after this popup closes (programmatically, via light-dismiss, or via Escape).
    /// </summary>
    public event Action? Closed;

    public MacPopup(MacElement? content = null)
    {
        Padding = new MacThickness(10f);
        MinWidth = 24f;
        MinHeight = 24f;
        if (content != null)
        {
            Content = content;
        }
    }

    /// <summary>
    /// Child visual element displayed inside the frosted popup container.
    /// </summary>
    public MacElement? Content
    {
        get => _content;
        set
        {
            if (ReferenceEquals(_content, value))
                return;

            if (_content != null)
                RemoveChild(_content);

            _content = value;
            if (_content != null)
                AddChild(_content);

            InvalidateMeasure();
            InvalidateVisual();
            _hostLayer?.RepositionAll();
        }
    }

    /// <summary>
    /// Anchor rectangle in window DIP coordinates relative to which this popup is positioned.
    /// </summary>
    public MacRect Anchor
    {
        get => _anchor;
        set
        {
            if (_anchor == value)
                return;

            _anchor = value;
            if (_activeEntry != null)
            {
                _activeEntry.Anchor = value;
                _hostLayer?.RepositionAll();
            }
        }
    }

    /// <summary>
    /// Preferred placement relative to <see cref="Anchor"/>.
    /// </summary>
    public MacPopupPlacement Placement
    {
        get => _placement;
        set
        {
            if (_placement == value)
                return;

            _placement = value;
            if (_activeEntry != null)
            {
                _activeEntry.Placement = value;
                _hostLayer?.RepositionAll();
            }
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gap in DIP between <see cref="Anchor"/> and this popup along the placement axis.
    /// </summary>
    public float Offset
    {
        get => _offset;
        set
        {
            if (Math.Abs(_offset - value) < 0.001f)
                return;

            _offset = value;
            if (_activeEntry != null)
            {
                _activeEntry.Offset = value;
                _hostLayer?.RepositionAll();
            }
        }
    }

    /// <summary>
    /// When <see langword="true"/>, clicking outside the popup automatically closes it.
    /// </summary>
    public bool LightDismiss
    {
        get => _lightDismiss;
        set
        {
            _lightDismiss = value;
            if (_activeEntry != null)
                _activeEntry.LightDismiss = value;
        }
    }

    /// <summary>
    /// When <see langword="true"/>, pressing Escape closes this popup when topmost.
    /// </summary>
    public bool CloseOnEscape
    {
        get => _closeOnEscape;
        set
        {
            _closeOnEscape = value;
            if (_activeEntry != null)
                _activeEntry.CloseOnEscape = value;
        }
    }

    /// <summary>
    /// Optional explicit Squircle corner radius in DIP. Defaults to theme-appropriate macOS popup rounding.
    /// </summary>
    public float? CornerRadius
    {
        get => _cornerRadius;
        set
        {
            if (_cornerRadius == value)
                return;

            _cornerRadius = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Controls whether the elevated macOS popup drop shadow is drawn.
    /// </summary>
    public bool ShowShadow
    {
        get => _showShadow;
        set
        {
            if (_showShadow == value)
                return;

            _showShadow = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Indicates whether this popup is currently hosted and visible in a <see cref="MacPopupLayer"/>.
    /// </summary>
    public bool IsOpen => _isOpen;

    /// <summary>
    /// Active <see cref="MacPopupEntry"/> in the hosting <see cref="MacPopupLayer"/>, or <see langword="null"/> when closed.
    /// </summary>
    public MacPopupEntry? ActiveEntry => _activeEntry;

    /// <summary>
    /// Resolved placement after automatic viewport edge flipping.
    /// </summary>
    public MacPopupPlacement ResolvedPlacement => _activeEntry?.ResolvedPlacement ?? _placement;

    /// <summary>
    /// Opens this popup inside <paramref name="layer"/> anchored to <paramref name="anchor"/>.
    /// </summary>
    public void Open(MacPopupLayer layer, MacRect anchor)
    {
        if (layer == null)
            throw new ArgumentNullException(nameof(layer));

        if (_isOpen)
            Close();

        _anchor = anchor;
        _hostLayer = layer;
        _isOpen = true;

        _activeEntry = layer.Open(
            this,
            anchor,
            _placement,
            _offset,
            _lightDismiss,
            _closeOnEscape,
            HandleEntryClosed);

        InvalidateMeasure();
        InvalidateVisual();
        Opened?.Invoke();
    }

    /// <summary>
    /// Resolves the hosting <see cref="MacPopupLayer"/> via <see cref="MacWindowRoot.FindFor(MacElement?)"/>
    /// and opens this popup anchored to <paramref name="ownerAnchor"/>'s bounds.
    /// Returns <see langword="true"/> if a hosting popup layer was found and the popup opened.
    /// </summary>
    public bool Open(MacElement ownerAnchor)
    {
        if (ownerAnchor == null)
            throw new ArgumentNullException(nameof(ownerAnchor));

        MacPopupLayer? layer = MacWindowRoot.FindFor(ownerAnchor)?.PopupLayer;
        if (layer == null)
            return false;

        Open(layer, ownerAnchor.Bounds);
        return true;
    }

    /// <summary>
    /// Closes this popup if currently open.
    /// </summary>
    public void Close()
    {
        if (!_isOpen)
            return;

        MacPopupLayer? layer = _hostLayer;
        MacPopupEntry? entry = _activeEntry;

        if (layer != null && entry != null && layer.Close(entry))
            return;

        HandleEntryClosed();
    }

    private void HandleEntryClosed()
    {
        if (!_isOpen && _activeEntry == null && _hostLayer == null)
            return;

        _isOpen = false;
        _activeEntry = null;
        _hostLayer = null;
        InvalidateVisual();
        Closed?.Invoke();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled)
            return;

        if (_closeOnEscape && _isOpen && e.Key == MacKey.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize innerAvailable = availableSize.Deflate(Padding);
        float contentW = 0f;
        float contentH = 0f;

        if (_content != null && _content.IsVisible)
        {
            MacSize measured = _content.Measure(innerAvailable);
            contentW = measured.Width;
            contentH = measured.Height;
        }

        return new MacSize(contentW + Padding.Horizontal, contentH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        if (_content != null && _content.IsVisible)
        {
            _content.Arrange(bounds.Deflate(Padding));
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = _cornerRadius ?? (theme.IsLiquidGlass ? 14f : 10f);
        MacCornerRadius corner = new(radius);
        MacBackdropBlurStyle glass = theme.OverlayGlass;

        // 1. Soft macOS floating popup elevation shadow
        if (_showShadow)
        {
            canvas.DrawShadow(Bounds, corner, theme.PopupShadow, squircle: true);
        }

        // 2. Frosted vibrancy / Liquid Glass surface
        canvas.DrawBackdropBlur(Bounds, corner, glass, squircle: true);

        // 3. Outer subtle contrast hairline in Dark mode for crisp floating edge separation
        if (theme.IsDark)
        {
            canvas.DrawRoundRect(
                Bounds.Inflate(0.5f, 0.5f),
                new MacCornerRadius(radius + 0.5f),
                fill: null,
                stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, 0.42)),
                strokeWidth: 0.75f,
                squircle: true);
        }

        // 4. Specular glass perimeter border
        canvas.DrawRoundRect(
            Bounds,
            corner,
            fill: null,
            stroke: ApplyElementOpacity(glass.SpecularBorderColor),
            strokeWidth: glass.BorderThickness,
            squircle: true);

        // 5. Refractive top specular highlight line
        if (glass.TopSpecularHighlight.HasValue && Bounds.Width > radius * 2f)
        {
            float rimInset = Math.Min(radius, Bounds.Width * 0.25f);
            canvas.DrawLine(
                new MacPoint(Bounds.Left + rimInset, Bounds.Top + 0.85f),
                new MacPoint(Bounds.Right - rimInset, Bounds.Top + 0.85f),
                ApplyElementOpacity(glass.TopSpecularHighlight.Value),
                1.05f,
                roundCap: true);
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Popup";
    }

    public override string? GetAccessibilityValue() => _isOpen ? "Open" : "Closed";

    public override bool? GetAccessibilityExpandedState() => _isOpen;
}

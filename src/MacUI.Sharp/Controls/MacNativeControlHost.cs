using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Hosts a native child control handle (such as a Win32 <c>HWND</c> for WebView2/CEF/VLC or a
/// Linux X11 <c>Window</c>) seamlessly inside the MacUI.Sharp retained visual tree.
/// Automatically synchronizes physical HiDPI pixel bounds and visibility with the owning
/// <see cref="IPlatformWindow.NativeChildHost"/>, and renders a styled macOS placeholder card
/// when running headless or before a native handle is attached.
/// </summary>
public class MacNativeControlHost : MacElement, IDisposable
{
    private IntPtr _childHandle;
    private string _placeholderText = "Native Control Host";
    private float _cornerRadius = 10f;

    private IMacNativeChildHost? _attachedHost;
    private IntPtr _attachedHandle;
    private bool _isAttached;
    private bool _isDisposed;

    public MacNativeControlHost(IntPtr childHandle = default, string? placeholderText = null)
    {
        _childHandle = childHandle;
        if (!string.IsNullOrEmpty(placeholderText))
            _placeholderText = placeholderText!;
    }

    /// <summary>
    /// Native OS child handle (<c>HWND</c> on Windows, <c>Window</c> on X11) to embed inside this host.
    /// Assigning <see cref="IntPtr.Zero"/> detaches any currently attached child handle.
    /// </summary>
    public IntPtr ChildHandle
    {
        get => _childHandle;
        set
        {
            if (_childHandle == value)
                return;

            if (_isAttached)
                Detach();

            _childHandle = value;
            SyncNativeHost();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Caption rendered inside the macOS placeholder card when no native handle is attached
    /// or when running in headless/design mode.
    /// </summary>
    public string PlaceholderText
    {
        get => _placeholderText;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_placeholderText, next, StringComparison.Ordinal))
                return;
            _placeholderText = next;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Corner radius (in DIP) used for the placeholder card and recessed border frame.
    /// </summary>
    public float CornerRadius
    {
        get => _cornerRadius;
        set
        {
            float clamped = Math.Max(0f, value);
            if (Math.Abs(_cornerRadius - clamped) <= 0.0001f)
                return;
            _cornerRadius = clamped;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets a value indicating whether <see cref="ChildHandle"/> is currently attached to an active
    /// <see cref="IMacNativeChildHost"/>.
    /// </summary>
    public bool IsHandleAttached => _isAttached && _attachedHandle != IntPtr.Zero;

    /// <summary>
    /// Gets the most recently synchronized physical pixel bounds sent to the native child host.
    /// </summary>
    public MacRect LastPhysicalBounds { get; private set; } = MacRect.Empty;

    /// <inheritdoc />
    protected override bool CanCullSubtreeByBounds => false;

    /// <summary>
    /// Attaches the specified native child handle to the owning window's native child host.
    /// </summary>
    public bool Attach(IntPtr childHandle)
    {
        ChildHandle = childHandle;
        SyncNativeHost();
        return IsHandleAttached;
    }

    /// <summary>
    /// Detaches any currently attached native child handle from the platform window host.
    /// </summary>
    public void Detach()
    {
        IMacNativeChildHost? host = _attachedHost;
        IntPtr handle = _attachedHandle;

        _attachedHost = null;
        _attachedHandle = IntPtr.Zero;
        _isAttached = false;
        LastPhysicalBounds = MacRect.Empty;

        if (host != null && handle != IntPtr.Zero)
        {
            host.UpdateChildBounds(handle, MacRect.Empty, visible: false);
            host.DetachChildHandle(handle);
        }

        InvalidateVisual();
    }

    /// <summary>
    /// Synchronizes attachment, physical HiDPI pixel bounds, and effective visibility with the
    /// owning <see cref="MacWindowRoot"/>'s <see cref="IPlatformWindow.NativeChildHost"/>.
    /// </summary>
    public void SyncNativeHost()
    {
        if (_isDisposed)
            return;

        if (!IsAttachedToVisualTree)
        {
            if (_isAttached)
                Detach();
            return;
        }

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        IPlatformWindow? window = root?.AttachedWindow;
        IMacNativeChildHost? host = window?.NativeChildHost;

        if (_childHandle == IntPtr.Zero || host == null)
        {
            if (_isAttached)
                Detach();
            return;
        }

        if (_isAttached && (!ReferenceEquals(_attachedHost, host) || _attachedHandle != _childHandle))
        {
            Detach();
        }

        if (!_isAttached)
        {
            if (!host.AttachChildHandle(_childHandle))
                return;

            _attachedHost = host;
            _attachedHandle = _childHandle;
            _isAttached = true;
        }

        float dpiScale = window!.DpiScale;
        if (float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 0f)
            dpiScale = 1f;

        MacRect inner = Bounds.Deflate(Padding);
        MacRect physical = inner.IsEmpty
            ? MacRect.Empty
            : new MacRect(
                (float)Math.Round(inner.X * dpiScale),
                (float)Math.Round(inner.Y * dpiScale),
                (float)Math.Round(inner.Width * dpiScale),
                (float)Math.Round(inner.Height * dpiScale));

        bool withinViewport = IsVisibleWithinClipAncestors(inner, root);
        bool visible = IsAttachedToVisualTree && IsEffectivelyVisible && !physical.IsEmpty && withinViewport;
        host.UpdateChildBounds(_attachedHandle, physical, visible);
        LastPhysicalBounds = physical;
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(Name))
            return Name!;
        return _placeholderText;
    }

    protected override void OnAttachedToVisualTree()
    {
        base.OnAttachedToVisualTree();
        SyncNativeHost();
    }

    protected override void OnDetachedFromVisualTree()
    {
        base.OnDetachedFromVisualTree();
        Detach();
    }

    protected override void OnEffectiveVisibilityChanged(bool isEffectivelyVisible)
    {
        base.OnEffectiveVisibilityChanged(isEffectivelyVisible);
        if (!_isAttached || _attachedHost == null || _attachedHandle == IntPtr.Zero)
            return;

        if (!isEffectivelyVisible)
        {
            _attachedHost.UpdateChildBounds(_attachedHandle, LastPhysicalBounds, visible: false);
        }
        else
        {
            SyncNativeHost();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 320f : Math.Max(0f, availableSize.Width);
        float h = float.IsInfinity(availableSize.Height) ? 200f : Math.Max(0f, availableSize.Height);
        return new MacSize(w, h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
        SyncNativeHost();
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        SyncNativeHost();

        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacCornerRadius corner = new(_cornerRadius);

        if (IsHandleAttached)
        {
            // Draw only a crisp hairline outer rim around the embedded native surface
            canvas.DrawRoundRect(
                inner,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(theme.BorderLow),
                strokeWidth: 1f,
                squircle: true);
            return;
        }

        // Styled macOS placeholder card for headless/design mode or detached state
        MacColor cardFill = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.045)
            : MacColor.FromRgba(0, 0, 0, 0.032);

        canvas.DrawRoundRect(
            inner,
            corner,
            new MacSolidBrush(ApplyElementOpacity(cardFill)),
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 1f,
            squircle: true);

        // Centered window/panel icon badge + placeholder text + status subtitle
        float badgeSize = Math.Min(36f, Math.Max(18f, Math.Min(inner.Width, inner.Height) * 0.25f));
        float totalBlockH = badgeSize + 8f + 18f + 16f;
        float topY = inner.Y + Math.Max(8f, (inner.Height - totalBlockH) * 0.5f);

        MacRect badgeRect = new(inner.CenterX - badgeSize * 0.5f, topY, badgeSize, badgeSize);
        MacColor badgeBg = theme.AccentColor.WithOpacity(theme.IsDark ? 0.18 : 0.10);
        canvas.DrawRoundRect(
            badgeRect,
            new MacCornerRadius(badgeSize * 0.28f),
            new MacSolidBrush(ApplyElementOpacity(badgeBg)),
            stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(0.28)),
            strokeWidth: 0.9f,
            squircle: true);

        MacRect iconRect = badgeRect.Deflate(badgeSize * 0.24f);
        canvas.DrawRoundRect(
            iconRect,
            new MacCornerRadius(3f),
            fill: null,
            stroke: ApplyElementOpacity(theme.AccentColor),
            strokeWidth: 1.5f,
            squircle: false);
        canvas.DrawLine(
            new MacPoint(iconRect.Left, iconRect.Top + iconRect.Height * 0.32f),
            new MacPoint(iconRect.Right, iconRect.Top + iconRect.Height * 0.32f),
            ApplyElementOpacity(theme.AccentColor),
            1.2f,
            roundCap: false);

        float titleY = badgeRect.Bottom + 8f;
        if (!string.IsNullOrEmpty(_placeholderText) && titleY + 16f <= inner.Bottom)
        {
            MacTextStyle titleStyle = theme.Typography.GetStyle(
                MacTypographyRole.Headline,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 13f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacUI.Sharp.Primitives.MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            canvas.DrawText(
                _placeholderText,
                new MacRect(inner.X + 12f, titleY, Math.Max(0f, inner.Width - 24f), 18f),
                titleStyle);
        }

        float subY = titleY + 19f;
        if (subY + 14f <= inner.Bottom)
        {
            string status = _childHandle == IntPtr.Zero
                ? "No native handle attached"
                : "Handle 0x" + _childHandle.ToInt64().ToString("X", System.Globalization.CultureInfo.InvariantCulture);

            MacTextStyle subStyle = theme.Typography.GetStyle(
                MacTypographyRole.Caption1,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 11f,
                VerticalAlignment = MacUI.Sharp.Primitives.MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            canvas.DrawText(
                status,
                new MacRect(inner.X + 12f, subY, Math.Max(0f, inner.Width - 24f), 16f),
                subStyle);
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;

        _isDisposed = true;
        Detach();
        _childHandle = IntPtr.Zero;
        GC.SuppressFinalize(this);
    }

    private bool IsVisibleWithinClipAncestors(MacRect innerBounds, MacWindowRoot? root)
    {
        if (innerBounds.IsEmpty)
            return false;

        MacRect clipped = innerBounds;

        MacElement? ancestor = Parent;
        while (ancestor != null)
        {
            if (ancestor.ClipToBounds && !ancestor.Bounds.IsEmpty)
            {
                MacRect ancestorClip = ancestor is MacScrollViewer
                    ? ancestor.Bounds.Deflate(ancestor.Padding)
                    : ancestor.Bounds;
                clipped = clipped.Intersect(ancestorClip);
                if (clipped.IsEmpty)
                    return false;
            }
            else if (ReferenceEquals(ancestor, root) && !ancestor.Bounds.IsEmpty)
            {
                clipped = clipped.Intersect(ancestor.Bounds);
                if (clipped.IsEmpty)
                    return false;
            }

            ancestor = ancestor.Parent;
        }

        MacRect? activeClip = MacRenderCullContext.ActiveClipRect;
        if (!MacRenderCullContext.IsPartialDirtyClip && activeClip.HasValue)
        {
            clipped = clipped.Intersect(activeClip.Value);
            if (clipped.IsEmpty)
                return false;
        }

        return !clipped.IsEmpty;
    }
}

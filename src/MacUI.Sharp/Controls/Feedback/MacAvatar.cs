using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Presence status indicators rendered as a crisp ringed dot on <see cref="MacAvatar"/>.
/// </summary>
public enum MacAvatarStatus
{
    None = 0,
    Online = 1,
    Busy = 2,
    Away = 3,
    Offline = 4
}

/// <summary>
/// Authentic Apple macOS user avatar displaying a clipped photo or a deterministic Apple-palette
/// gradient monogram with optically centered initials and an optional presence status ring dot.
/// </summary>
public class MacAvatar : MacElement
{
    private static readonly MacColor[] ApplePaletteLight =
    {
        MacColor.FromHex("#007AFF"), // Blue
        MacColor.FromHex("#5856D6"), // Indigo
        MacColor.FromHex("#AF52DE"), // Purple
        MacColor.FromHex("#FF2D55"), // Pink
        MacColor.FromHex("#FF3B30"), // Red
        MacColor.FromHex("#FF9500"), // Orange
        MacColor.FromHex("#34C759"), // Green
        MacColor.FromHex("#32ADE6")  // Cyan / Teal
    };

    private static readonly MacColor[] ApplePaletteDark =
    {
        MacColor.FromHex("#0A84FF"), // Blue
        MacColor.FromHex("#5E5CE6"), // Indigo
        MacColor.FromHex("#BF5AF2"), // Purple
        MacColor.FromHex("#FF375F"), // Pink
        MacColor.FromHex("#FF453A"), // Red
        MacColor.FromHex("#FF9F0A"), // Orange
        MacColor.FromHex("#30D158"), // Green
        MacColor.FromHex("#64D2FF")  // Cyan / Teal
    };

    private string? _displayName;
    private string? _initials;
    private MacImageSource? _imageSource;
    private float _size = 36f;
    private bool _isCircular = true;
    private MacColor? _backgroundColor;
    private MacAvatarStatus _status = MacAvatarStatus.None;
    private MacColor? _ringBorderColor;
    private float _ringBorderWidth;

    public MacAvatar(string? displayName = null, float size = 36f, MacAvatarStatus status = MacAvatarStatus.None)
    {
        _displayName = displayName;
        _size = Math.Max(16f, size);
        _status = status;
    }

    public string? DisplayName
    {
        get => _displayName;
        set
        {
            if (string.Equals(_displayName, value, StringComparison.Ordinal)) return;
            _displayName = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Explicit monogram initials override. When null or whitespace, initials are derived from <see cref="DisplayName"/>.
    /// </summary>
    public string? Initials
    {
        get => _initials;
        set
        {
            if (string.Equals(_initials, value, StringComparison.Ordinal)) return;
            _initials = value;
            InvalidateVisual();
        }
    }

    public MacImageSource? ImageSource
    {
        get => _imageSource;
        set
        {
            if (ReferenceEquals(_imageSource, value)) return;
            _imageSource = value;
            InvalidateVisual();
        }
    }

    public float Size
    {
        get => _size;
        set
        {
            float clamped = Math.Max(16f, value);
            if (MathHelper.Approximately(_size, clamped)) return;
            _size = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool IsCircular
    {
        get => _isCircular;
        set
        {
            if (_isCircular == value) return;
            _isCircular = value;
            InvalidateVisual();
        }
    }

    public MacColor? BackgroundColor
    {
        get => _backgroundColor;
        set
        {
            if (_backgroundColor == value) return;
            _backgroundColor = value;
            InvalidateVisual();
        }
    }

    public MacAvatarStatus Status
    {
        get => _status;
        set
        {
            if (_status == value) return;
            _status = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional cutout ring color drawn around the avatar perimeter (commonly set by <see cref="MacAvatarGroup"/>).
    /// </summary>
    public MacColor? RingBorderColor
    {
        get => _ringBorderColor;
        set
        {
            if (_ringBorderColor == value) return;
            _ringBorderColor = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Width of the optional outer cutout ring around the avatar perimeter.
    /// </summary>
    public float RingBorderWidth
    {
        get => _ringBorderWidth;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_ringBorderWidth, clamped)) return;
            _ringBorderWidth = clamped;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets the resolved uppercase monogram text derived from <see cref="Initials"/> or <see cref="DisplayName"/>.
    /// </summary>
    public string ResolvedInitials
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_initials))
            {
                string trimmed = _initials!.Trim();
                return trimmed.Length <= 2
                    ? trimmed.ToUpperInvariant()
                    : trimmed.Substring(0, 2).ToUpperInvariant();
            }

            return ExtractInitials(_displayName);
        }
    }

    /// <summary>
    /// Resolves the deterministic Apple-palette base color for this avatar in the given theme.
    /// </summary>
    public MacColor ResolveBackdropColor(MacTheme theme)
    {
        if (_backgroundColor.HasValue)
            return _backgroundColor.Value;

        string seed = !string.IsNullOrWhiteSpace(_displayName)
            ? _displayName!.Trim()
            : ResolvedInitials;

        MacColor[] palette = theme.IsDark ? ApplePaletteDark : ApplePaletteLight;
        if (string.IsNullOrEmpty(seed))
            return MacSystemColors.SystemGray.Resolve(theme.IsDark);

        uint hash = ComputeDeterministicHash(seed);
        return palette[hash % (uint)palette.Length];
    }

    protected override MacSize MeasureOverride(MacSize availableSize) =>
        new(_size + Padding.Horizontal, _size + Padding.Vertical);

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        float d = Math.Min(inner.Width, inner.Height);
        if (d <= 2f)
            return;

        MacRect avatarRect = new(
            inner.X + (inner.Width - d) * 0.5f,
            inner.Y + (inner.Height - d) * 0.5f,
            d,
            d);

        bool useSquircle = !_isCircular;
        float cornerR = _isCircular ? d * 0.5f : d * 0.24f;
        MacCornerRadius corner = new(cornerR);

        // Optional outer separation ring (used for overlapping avatar stacks)
        if (_ringBorderWidth > 0.1f)
        {
            MacRect ringRect = avatarRect.Inflate(_ringBorderWidth, _ringBorderWidth);
            MacColor ringColor = _ringBorderColor ?? (theme.IsLiquidGlass ? theme.WindowBackground : theme.CardBackground);
            if (_isCircular)
            {
                canvas.DrawEllipse(ringRect, new MacSolidBrush(ApplyElementOpacity(ringColor)));
            }
            else
            {
                canvas.DrawRoundRect(
                    ringRect,
                    new MacCornerRadius(cornerR + _ringBorderWidth),
                    new MacSolidBrush(ApplyElementOpacity(ringColor)),
                    squircle: true);
            }
        }

        // Subtle ambient elevation shadow
        MacBoxShadow shadow = new(
            0f,
            1.5f,
            4f,
            0f,
            MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.38 : 0.14));
        canvas.DrawShadow(avatarRect, corner, shadow, squircle: useSquircle);

        if (_imageSource != null)
        {
            canvas.DrawImage(
                _imageSource,
                avatarRect,
                MacImageStretch.UniformToFill,
                opacity: EffectiveOpacity,
                clipRadius: corner,
                squircle: useSquircle);

            MacColor rimStroke = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.18)
                : MacColor.FromRgba(0, 0, 0, 0.10);

            if (_isCircular)
            {
                canvas.DrawEllipse(avatarRect, fill: null, stroke: ApplyElementOpacity(rimStroke), strokeWidth: 0.75f);
            }
            else
            {
                canvas.DrawRoundRect(avatarRect, corner, fill: null, stroke: ApplyElementOpacity(rimStroke), strokeWidth: 0.75f, squircle: true);
            }
        }
        else
        {
            MacColor baseColor = ResolveBackdropColor(theme);
            MacColor topColor = baseColor.Lighten(15);
            MacColor bottomColor = baseColor.Darken(12);
            MacBrush gradient = MacLinearGradientBrush.Vertical(
                ApplyElementOpacity(topColor),
                ApplyElementOpacity(bottomColor));

            MacColor borderStroke = ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.20 : 0.28));

            if (_isCircular)
            {
                canvas.DrawEllipse(avatarRect, gradient, stroke: borderStroke, strokeWidth: 0.85f);
            }
            else
            {
                canvas.DrawRoundRect(avatarRect, corner, gradient, stroke: borderStroke, strokeWidth: 0.85f, squircle: true);
            }

            string initials = ResolvedInitials;
            if (!string.IsNullOrEmpty(initials))
            {
                float fontSize = MathHelper.Clamp(d * (initials.Length == 1 ? 0.44f : 0.37f), 9f, 44f);
                MacTextStyle style = theme.Typography.Headline with
                {
                    FontSize = fontSize,
                    Weight = MacFontWeight.SemiBold,
                    LetterSpacing = initials.Length > 1 ? 0.35f : 0f,
                    Color = ApplyElementOpacity(MacColor.White),
                    Alignment = MacTextAlignment.Center,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.None
                };

                canvas.DrawText(initials, avatarRect, style);
            }
            else
            {
                DrawPersonSilhouette(canvas, avatarRect, ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.90)));
            }
        }

        if (_status != MacAvatarStatus.None)
        {
            DrawStatusIndicator(canvas, theme, avatarRect, d);
        }
    }

    private void DrawStatusIndicator(IMacCanvas canvas, MacTheme theme, MacRect avatarRect, float d)
    {
        float dotSize = MathHelper.Clamp(d * 0.28f, 7.5f, 14f);
        float ringPad = MathHelper.Clamp(d * 0.055f, 1.5f, 2.5f);

        float cx = _isCircular
            ? avatarRect.CenterX + d * 0.355f
            : avatarRect.Right - dotSize * 0.35f;
        float cy = _isCircular
            ? avatarRect.CenterY + d * 0.355f
            : avatarRect.Bottom - dotSize * 0.35f;

        MacRect dotRect = new(cx - dotSize * 0.5f, cy - dotSize * 0.5f, dotSize, dotSize);
        MacRect ringRect = dotRect.Inflate(ringPad, ringPad);

        MacColor ringColor = _ringBorderColor ?? (theme.IsLiquidGlass ? theme.WindowBackground : theme.CardBackground);
        canvas.DrawEllipse(ringRect, new MacSolidBrush(ApplyElementOpacity(ringColor)));

        MacColor statusColor = ResolveStatusColor(theme);
        canvas.DrawEllipse(
            dotRect,
            MacLinearGradientBrush.Vertical(
                ApplyElementOpacity(statusColor.Lighten(10)),
                ApplyElementOpacity(statusColor.Darken(6))),
            stroke: ApplyElementOpacity(statusColor.Darken(18).WithOpacity(0.40)),
            strokeWidth: 0.5f);
    }

    private MacColor ResolveStatusColor(MacTheme theme) =>
        _status switch
        {
            MacAvatarStatus.Online => MacSystemColors.SystemGreen.Resolve(theme.IsDark),
            MacAvatarStatus.Busy => MacSystemColors.SystemRed.Resolve(theme.IsDark),
            MacAvatarStatus.Away => MacSystemColors.SystemOrange.Resolve(theme.IsDark),
            MacAvatarStatus.Offline => MacSystemColors.SystemGray.Resolve(theme.IsDark),
            _ => MacColor.Transparent
        };

    private static void DrawPersonSilhouette(IMacCanvas canvas, MacRect rect, MacColor color)
    {
        float d = rect.Width;
        float headD = d * 0.30f;
        MacRect headRect = new(
            rect.CenterX - headD * 0.5f,
            rect.Top + d * 0.22f,
            headD,
            headD);

        canvas.DrawEllipse(headRect, new MacSolidBrush(color));

        // Rounded shoulders arc
        float shW = d * 0.54f;
        float shTop = headRect.Bottom + d * 0.06f;
        float shBottom = rect.Bottom - d * 0.14f;
        float cx = rect.CenterX;

        var shoulders = new MacVectorPath();
        shoulders.MoveTo(cx - shW * 0.5f, shBottom);
        shoulders.CubicTo(
            cx - shW * 0.5f, shTop,
            cx + shW * 0.5f, shTop,
            cx + shW * 0.5f, shBottom);
        shoulders.Close();

        canvas.DrawPath(shoulders, new MacSolidBrush(color));
    }

    private static string ExtractInitials(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        string[] parts = name!.Trim().Split(new[] { ' ', '\t', '\r', '\n', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return string.Empty;

        if (parts.Length == 1)
            return char.ToUpperInvariant(parts[0][0]).ToString();

        char first = char.ToUpperInvariant(parts[0][0]);
        char last = char.ToUpperInvariant(parts[parts.Length - 1][0]);
        return new string(new[] { first, last });
    }

    private static uint ComputeDeterministicHash(string input)
    {
        const uint offsetBasis = 2166136261u;
        const uint prime = 16777619u;
        uint hash = offsetBasis;
        for (int i = 0; i < input.Length; i++)
        {
            hash ^= char.ToUpperInvariant(input[i]);
            hash *= prime;
        }

        return hash;
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Image;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_displayName))
            return _displayName!;
        string initials = ResolvedInitials;
        if (!string.IsNullOrWhiteSpace(initials))
            return initials;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Avatar";
    }

    public override string? GetAccessibilityValue() =>
        _status != MacAvatarStatus.None ? _status.ToString() : null;
}

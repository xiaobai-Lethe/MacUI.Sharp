using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Design;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Exact HSV/sRGB color space conversions, hex parsing, and checkerboard rendering utilities
/// compatible with .NET Framework 4.8 and .NET 8–11.
/// </summary>
public static class MacColorSpaceMath
{
    /// <summary>
    /// Converts an sRGB <see cref="MacColor"/> to HSV coordinates:
    /// Hue <c>H</c> in <c>[0, 360)</c>, Saturation <c>S</c> in <c>[0, 1]</c>, and Value/Brightness <c>V</c> in <c>[0, 1]</c>.
    /// </summary>
    public static (double H, double S, double V) RgbToHsv(MacColor color)
    {
        double r = color.R / 255.0;
        double g = color.G / 255.0;
        double b = color.B / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;

        double v = max;
        double s = max <= 1e-12 ? 0.0 : delta / max;
        double h = 0.0;

        if (delta > 1e-12)
        {
            if (max == r)
            {
                h = 60.0 * (((g - b) / delta) % 6.0);
            }
            else if (max == g)
            {
                h = 60.0 * (((b - r) / delta) + 2.0);
            }
            else
            {
                h = 60.0 * (((r - g) / delta) + 4.0);
            }

            if (h < 0.0)
                h += 360.0;
            if (h >= 360.0)
                h -= 360.0;
        }

        return (h, MathHelper.Clamp(s, 0.0, 1.0), MathHelper.Clamp(v, 0.0, 1.0));
    }

    /// <summary>
    /// Converts HSV coordinates (<paramref name="h"/> in degrees, <paramref name="s"/> in <c>[0, 1]</c>,
    /// <paramref name="v"/> in <c>[0, 1]</c>) back to an sRGB <see cref="MacColor"/> with round-trip accuracy.
    /// </summary>
    public static MacColor HsvToRgb(double h, double s, double v, byte alpha = 255)
    {
        if (double.IsNaN(h) || double.IsInfinity(h))
            h = 0.0;
        if (double.IsNaN(s) || double.IsInfinity(s))
            s = 0.0;
        if (double.IsNaN(v) || double.IsInfinity(v))
            v = 0.0;

        double hue = h % 360.0;
        if (hue < 0.0)
            hue += 360.0;

        double sat = MathHelper.Clamp(s, 0.0, 1.0);
        double val = MathHelper.Clamp(v, 0.0, 1.0);

        double c = val * sat;
        double sector = hue / 60.0;
        double x = c * (1.0 - Math.Abs((sector % 2.0) - 1.0));
        double m = val - c;

        double r1;
        double g1;
        double b1;

        int sectorIndex = ((int)Math.Floor(sector)) % 6;
        switch (sectorIndex)
        {
            case 0:
                r1 = c; g1 = x; b1 = 0.0;
                break;
            case 1:
                r1 = x; g1 = c; b1 = 0.0;
                break;
            case 2:
                r1 = 0.0; g1 = c; b1 = x;
                break;
            case 3:
                r1 = 0.0; g1 = x; b1 = c;
                break;
            case 4:
                r1 = x; g1 = 0.0; b1 = c;
                break;
            default:
                r1 = c; g1 = 0.0; b1 = x;
                break;
        }

        byte r = (byte)Math.Round(MathHelper.Clamp((r1 + m) * 255.0, 0.0, 255.0));
        byte g = (byte)Math.Round(MathHelper.Clamp((g1 + m) * 255.0, 0.0, 255.0));
        byte b = (byte)Math.Round(MathHelper.Clamp((b1 + m) * 255.0, 0.0, 255.0));

        return new MacColor(alpha, r, g, b);
    }

    /// <summary>
    /// Attempts to parse a hex color string (<c>#RGB</c>, <c>#ARGB</c>, <c>#RRGGBB</c>, or <c>#AARRGGBB</c>,
    /// with or without a leading <c>#</c>).
    /// </summary>
    public static bool TryParseHex(string? hex, out MacColor color)
    {
        color = MacColor.Transparent;
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        string clean = hex!.Trim();
        if (clean.Length > 0 && clean[0] == '#')
            clean = clean.Substring(1);

        if (clean.Length == 3)
        {
            if (!TryParseHexNibble(clean[0], out int r) ||
                !TryParseHexNibble(clean[1], out int g) ||
                !TryParseHexNibble(clean[2], out int b))
            {
                return false;
            }

            color = new MacColor(255, (byte)(r * 17), (byte)(g * 17), (byte)(b * 17));
            return true;
        }

        if (clean.Length == 4)
        {
            if (!TryParseHexNibble(clean[0], out int a) ||
                !TryParseHexNibble(clean[1], out int r) ||
                !TryParseHexNibble(clean[2], out int g) ||
                !TryParseHexNibble(clean[3], out int b))
            {
                return false;
            }

            color = new MacColor((byte)(a * 17), (byte)(r * 17), (byte)(g * 17), (byte)(b * 17));
            return true;
        }

        if (clean.Length == 6)
        {
            if (!TryParseHexByte(clean, 0, out byte r) ||
                !TryParseHexByte(clean, 2, out byte g) ||
                !TryParseHexByte(clean, 4, out byte b))
            {
                return false;
            }

            color = new MacColor(255, r, g, b);
            return true;
        }

        if (clean.Length == 8)
        {
            if (!TryParseHexByte(clean, 0, out byte a) ||
                !TryParseHexByte(clean, 2, out byte r) ||
                !TryParseHexByte(clean, 4, out byte g) ||
                !TryParseHexByte(clean, 6, out byte b))
            {
                return false;
            }

            color = new MacColor(a, r, g, b);
            return true;
        }

        return false;
    }

    internal static void DrawCheckerboard(
        IMacCanvas canvas,
        MacRect rect,
        float cellSize,
        bool isDark,
        float opacity)
    {
        if (rect.IsEmpty || cellSize <= 0.5f)
            return;

        MacColor lightCell = isDark
            ? MacColor.FromHex("#48484C")
            : MacColor.FromHex("#FFFFFF");
        MacColor darkCell = isDark
            ? MacColor.FromHex("#2C2C30")
            : MacColor.FromHex("#D4D4D8");

        if (opacity < 0.999f)
        {
            lightCell = lightCell.MultiplyOpacity(opacity);
            darkCell = darkCell.MultiplyOpacity(opacity);
        }

        canvas.DrawRect(rect, new MacSolidBrush(lightCell));

        MacSolidBrush darkBrush = new(darkCell);
        int cols = Math.Min(96, (int)Math.Ceiling(rect.Width / cellSize));
        int rows = Math.Min(96, (int)Math.Ceiling(rect.Height / cellSize));

        for (int row = 0; row < rows; row++)
        {
            float y = rect.Y + row * cellSize;
            float h = Math.Min(cellSize, rect.Bottom - y);
            if (h <= 0f)
                break;

            int startCol = (row & 1) == 0 ? 1 : 0;
            for (int col = startCol; col < cols; col += 2)
            {
                float x = rect.X + col * cellSize;
                float w = Math.Min(cellSize, rect.Right - x);
                if (w <= 0f)
                    break;

                canvas.DrawRect(new MacRect(x, y, w, h), darkBrush);
            }
        }
    }

    private static bool TryParseHexNibble(char c, out int value)
    {
        if (c >= '0' && c <= '9')
        {
            value = c - '0';
            return true;
        }

        if (c >= 'a' && c <= 'f')
        {
            value = 10 + (c - 'a');
            return true;
        }

        if (c >= 'A' && c <= 'F')
        {
            value = 10 + (c - 'A');
            return true;
        }

        value = 0;
        return false;
    }

    private static bool TryParseHexByte(string hex, int index, out byte value)
    {
        if (TryParseHexNibble(hex[index], out int hi) &&
            TryParseHexNibble(hex[index + 1], out int lo))
        {
            value = (byte)((hi << 4) | lo);
            return true;
        }

        value = 0;
        return false;
    }
}

/// <summary>
/// Authentic Apple macOS Sequoia &amp; Liquid Glass color panel featuring a 2D Saturation × Brightness
/// gradient spectrum square with white/black-ringed crosshair reticle, rainbow Hue slider bar,
/// checkerboard Alpha slider bar, live preview swatch with Hex &amp; OKLCH perceptual readouts,
/// and clickable Apple system accent preset swatches.
/// </summary>
public class MacColorPicker : MacElement
{
    private const float DefaultPanelWidth = 264f;
    private const float SpectrumHeight = 148f;
    private const float SliderRowHeight = 20f;
    private const float SliderTrackHeight = 12f;
    private const float SliderThumbDiameter = 17f;
    private const float ReadoutRowHeight = 36f;
    private const float SwatchSize = 18f;
    private const float SwatchGap = 3.5f;
    private const float SectionGap = 10f;

    private static readonly MacColor[] DefaultApplePresets =
    {
        MacSystemColors.SystemBlue.Light,      // #007AFF
        MacSystemColors.SystemPurple.Light,    // #AF52DE
        MacSystemColors.SystemPink.Light,      // #FF2D55
        MacSystemColors.SystemRed.Light,       // #FF3B30
        MacSystemColors.SystemOrange.Light,    // #FF9500
        MacSystemColors.SystemYellow.Light,    // #FFCC00
        MacSystemColors.SystemGreen.Light,     // #34C759
        MacSystemColors.SystemGray.Light,      // #8E8E93 (Graphite)
        MacColor.Black,                        // #000000
        MacColor.FromHex("#C7C7CC"),           // Light Neutral Gray
        MacColor.White                         // #FFFFFF
    };

    private static readonly MacGradientStop[] RainbowHueStops =
    {
        new(0f / 6f, MacColor.FromRgb(255, 0, 0)),
        new(1f / 6f, MacColor.FromRgb(255, 255, 0)),
        new(2f / 6f, MacColor.FromRgb(0, 255, 0)),
        new(3f / 6f, MacColor.FromRgb(0, 255, 255)),
        new(4f / 6f, MacColor.FromRgb(0, 0, 255)),
        new(5f / 6f, MacColor.FromRgb(255, 0, 255)),
        new(6f / 6f, MacColor.FromRgb(255, 0, 0))
    };

    private enum DragRegion
    {
        None = 0,
        Spectrum = 1,
        Hue = 2,
        Alpha = 3
    }

    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();

    private MacColor _selectedColor;
    private double _hue;
    private double _saturation;
    private double _brightness;
    private double _alpha = 1.0;

    private bool _showAlphaSlider = true;
    private bool _showOklchReadout = true;
    private bool _showApplePresets = true;
    private bool _showContainerChrome = true;
    private IReadOnlyList<MacColor> _presetSwatches = DefaultApplePresets;

    private DragRegion _dragRegion = DragRegion.None;
    private int _hoveredPresetIndex = -1;
    private bool _isHexChipHovered;
    private bool _isEditingHex;
    private string _hexEditBuffer = string.Empty;

    /// <summary>
    /// Raised whenever <see cref="SelectedColor"/> changes.
    /// </summary>
    public event Action<MacColor>? ColorChanged;

    public MacColorPicker()
        : this(MacSystemColors.SystemBlue.Light)
    {
    }

    public MacColorPicker(MacColor initialColor)
    {
        Padding = new MacThickness(12f);
        IsFocusable = true;
        Cursor = MacCursorType.Arrow;
        ApplyColorCore(initialColor, raiseEvent: false);
    }

    /// <summary>
    /// Currently selected <see cref="MacColor"/> (including alpha).
    /// </summary>
    public MacColor SelectedColor
    {
        get => _selectedColor;
        set => SetColor(value);
    }

    /// <summary>
    /// Hue component in degrees (<c>0..360</c>).
    /// </summary>
    public double Hue
    {
        get => _hue;
        set => SetHsv(value, _saturation, _brightness, _alpha);
    }

    /// <summary>
    /// Saturation component (<c>0..1</c>).
    /// </summary>
    public double Saturation
    {
        get => _saturation;
        set => SetHsv(_hue, value, _brightness, _alpha);
    }

    /// <summary>
    /// Brightness/Value component (<c>0..1</c>).
    /// </summary>
    public double Brightness
    {
        get => _brightness;
        set => SetHsv(_hue, _saturation, value, _alpha);
    }

    /// <summary>
    /// Alpha/Opacity component (<c>0..1</c>).
    /// </summary>
    public double Alpha
    {
        get => _alpha;
        set => SetHsv(_hue, _saturation, _brightness, value);
    }

    /// <summary>
    /// Controls visibility of the checkerboard Alpha slider bar. Defaults to <see langword="true"/>.
    /// </summary>
    public bool ShowAlphaSlider
    {
        get => _showAlphaSlider;
        set
        {
            if (_showAlphaSlider == value)
                return;

            _showAlphaSlider = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Controls visibility of the perceptual OKLCH (<c>L / C / H</c>) readout line. Defaults to <see langword="true"/>.
    /// </summary>
    public bool ShowOklchReadout
    {
        get => _showOklchReadout;
        set
        {
            if (_showOklchReadout == value)
                return;

            _showOklchReadout = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Controls visibility of the clickable Apple preset swatch row. Defaults to <see langword="true"/>.
    /// </summary>
    public bool ShowApplePresets
    {
        get => _showApplePresets;
        set
        {
            if (_showApplePresets == value)
                return;

            _showApplePresets = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, renders standalone macOS card/Liquid Glass panel chrome around the color picker.
    /// Embedded popovers such as <see cref="MacColorWell"/> set this to <see langword="false"/> to avoid nested borders.
    /// </summary>
    public bool ShowContainerChrome
    {
        get => _showContainerChrome;
        set
        {
            if (_showContainerChrome == value)
                return;

            _showContainerChrome = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Clickable preset color swatches shown along the bottom row.
    /// Defaults to Apple's 8 system accent colors plus black, neutral gray, and white.
    /// </summary>
    public IReadOnlyList<MacColor> PresetSwatches
    {
        get => _presetSwatches;
        set
        {
            _presetSwatches = value ?? DefaultApplePresets;
            _hoveredPresetIndex = -1;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Sets the selected color from an sRGB <see cref="MacColor"/>, preserving hue when setting achromatic colors.
    /// </summary>
    public void SetColor(MacColor color)
    {
        ApplyColorCore(color, raiseEvent: true);
    }

    /// <summary>
    /// Parses a hex string (<c>#RGB</c>, <c>#ARGB</c>, <c>#RRGGBB</c>, or <c>#AARRGGBB</c>) and updates <see cref="SelectedColor"/>.
    /// Returns <see langword="true"/> when parsed successfully, or <see langword="false"/> if invalid.
    /// </summary>
    public bool SetFromHex(string hex)
    {
        if (!MacColorSpaceMath.TryParseHex(hex, out MacColor parsed))
            return false;

        SetColor(parsed);
        return true;
    }

    /// <summary>
    /// Updates <see cref="Hue"/>, <see cref="Saturation"/>, <see cref="Brightness"/>, and <see cref="Alpha"/>
    /// simultaneously and recomputes <see cref="SelectedColor"/>.
    /// </summary>
    public void SetHsv(double h, double s, double v, double alpha = 1.0)
    {
        double normalizedH = NormalizeSliderHue(h);
        double clampedS = double.IsNaN(s) ? 0.0 : MathHelper.Clamp(s, 0.0, 1.0);
        double clampedV = double.IsNaN(v) ? 0.0 : MathHelper.Clamp(v, 0.0, 1.0);
        double clampedA = double.IsNaN(alpha) ? 1.0 : MathHelper.Clamp(alpha, 0.0, 1.0);

        byte alphaByte = (byte)Math.Round(clampedA * 255.0);
        MacColor nextColor = MacColorSpaceMath.HsvToRgb(normalizedH, clampedS, clampedV, alphaByte);

        bool hsvChanged =
            !MathHelper.Approximately(_hue, normalizedH, 1e-6) ||
            !MathHelper.Approximately(_saturation, clampedS, 1e-6) ||
            !MathHelper.Approximately(_brightness, clampedV, 1e-6) ||
            !MathHelper.Approximately(_alpha, clampedA, 1e-6);

        bool colorChanged = _selectedColor != nextColor;

        _hue = normalizedH;
        _saturation = clampedS;
        _brightness = clampedV;
        _alpha = clampedA;
        _selectedColor = nextColor;

        if (!_isEditingHex)
        {
            _hexEditBuffer = FormatHexDisplay(_selectedColor);
        }

        if (hsvChanged || colorChanged)
        {
            InvalidateVisual();
        }

        if (colorChanged)
        {
            ColorChanged?.Invoke(_selectedColor);
        }
    }

    /// <inheritdoc />
    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled || Bounds.IsEmpty)
            return;

        PanelLayout layout = ComputeLayout(Bounds);

        // 1. 2D Saturation × Brightness spectrum square
        if (!layout.SpectrumRect.IsEmpty && layout.SpectrumRect.Contains(e.Position))
        {
            CommitHexEditIfActive();
            _dragRegion = DragRegion.Spectrum;
            UpdateSpectrumFromPoint(e.Position, layout.SpectrumRect);
            e.Handled = true;
            return;
        }

        // 2. Rainbow Hue slider bar
        if (!layout.HueRowRect.IsEmpty && layout.HueRowRect.Contains(e.Position))
        {
            CommitHexEditIfActive();
            _dragRegion = DragRegion.Hue;
            UpdateHueFromPoint(e.Position, layout.HueTrackRect);
            e.Handled = true;
            return;
        }

        // 3. Checkerboard Alpha slider bar
        if (_showAlphaSlider && !layout.AlphaRowRect.IsEmpty && layout.AlphaRowRect.Contains(e.Position))
        {
            CommitHexEditIfActive();
            _dragRegion = DragRegion.Alpha;
            UpdateAlphaFromPoint(e.Position, layout.AlphaTrackRect);
            e.Handled = true;
            return;
        }

        // 4. Clickable Hex readout chip
        if (!layout.HexChipRect.IsEmpty && layout.HexChipRect.Contains(e.Position))
        {
            _isEditingHex = true;
            _hexEditBuffer = FormatHexDisplay(_selectedColor);
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        // 5. Clickable Apple preset swatch row
        if (_showApplePresets && layout.PresetRects.Length > 0)
        {
            for (int i = 0; i < layout.PresetRects.Length; i++)
            {
                if (layout.PresetRects[i].Inflate(1.5f, 1.5f).Contains(e.Position))
                {
                    CommitHexEditIfActive();
                    SetColor(_presetSwatches[i]);
                    e.Handled = true;
                    return;
                }
            }
        }

        if (_isEditingHex)
        {
            CommitHexEditIfActive();
        }
    }

    /// <inheritdoc />
    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (Bounds.IsEmpty)
            return;

        PanelLayout layout = ComputeLayout(Bounds);

        if (_dragRegion != DragRegion.None && IsEnabled)
        {
            switch (_dragRegion)
            {
                case DragRegion.Spectrum:
                    UpdateSpectrumFromPoint(e.Position, layout.SpectrumRect);
                    break;
                case DragRegion.Hue:
                    UpdateHueFromPoint(e.Position, layout.HueTrackRect);
                    break;
                case DragRegion.Alpha:
                    UpdateAlphaFromPoint(e.Position, layout.AlphaTrackRect);
                    break;
            }

            e.Handled = true;
            return;
        }

        int nextPresetHover = -1;
        if (_showApplePresets && IsEnabled)
        {
            for (int i = 0; i < layout.PresetRects.Length; i++)
            {
                if (layout.PresetRects[i].Inflate(1.5f, 1.5f).Contains(e.Position))
                {
                    nextPresetHover = i;
                    break;
                }
            }
        }

        bool nextHexHover = IsEnabled && !layout.HexChipRect.IsEmpty && layout.HexChipRect.Contains(e.Position);
        bool overInteractive =
            nextPresetHover >= 0 ||
            (!layout.SpectrumRect.IsEmpty && layout.SpectrumRect.Contains(e.Position)) ||
            (!layout.HueRowRect.IsEmpty && layout.HueRowRect.Contains(e.Position)) ||
            (_showAlphaSlider && !layout.AlphaRowRect.IsEmpty && layout.AlphaRowRect.Contains(e.Position));

        Cursor = nextHexHover
            ? MacCursorType.IBeam
            : overInteractive
                ? MacCursorType.Hand
                : MacCursorType.Arrow;

        if (_hoveredPresetIndex != nextPresetHover || _isHexChipHovered != nextHexHover)
        {
            _hoveredPresetIndex = nextPresetHover;
            _isHexChipHovered = nextHexHover;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_dragRegion != DragRegion.None)
        {
            _dragRegion = DragRegion.None;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredPresetIndex != -1 || _isHexChipHovered)
        {
            _hoveredPresetIndex = -1;
            _isHexChipHovered = false;
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        bool primary = (e.Modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Meta)) != 0;
        bool shift = (e.Modifiers & MacKeyModifiers.Shift) != 0;

        if (primary)
        {
            if (e.Key == MacKey.C)
            {
                ResolveClipboard().SetText(FormatHexDisplay(_selectedColor));
                e.Handled = true;
                return;
            }

            if (e.Key == MacKey.V)
            {
                string? pasted = ResolveClipboard().GetText();
                if (!string.IsNullOrWhiteSpace(pasted) && SetFromHex(pasted!))
                {
                    _isEditingHex = false;
                }
                e.Handled = true;
                return;
            }
        }

        if (_isEditingHex)
        {
            switch (e.Key)
            {
                case MacKey.Backspace:
                    if (_hexEditBuffer.Length > 0)
                    {
                        _hexEditBuffer = _hexEditBuffer.Substring(0, _hexEditBuffer.Length - 1);
                        InvalidateVisual();
                    }
                    e.Handled = true;
                    return;

                case MacKey.Enter:
                    CommitHexEditIfActive();
                    e.Handled = true;
                    return;

                case MacKey.Escape:
                    _isEditingHex = false;
                    _hexEditBuffer = FormatHexDisplay(_selectedColor);
                    InvalidateVisual();
                    e.Handled = true;
                    return;
            }

            return;
        }

        double step = shift ? 0.05 : 0.02;
        switch (e.Key)
        {
            case MacKey.Left:
                SetHsv(_hue, _saturation - step, _brightness, _alpha);
                e.Handled = true;
                break;

            case MacKey.Right:
                SetHsv(_hue, _saturation + step, _brightness, _alpha);
                e.Handled = true;
                break;

            case MacKey.Up:
                SetHsv(_hue, _saturation, _brightness + step, _alpha);
                e.Handled = true;
                break;

            case MacKey.Down:
                SetHsv(_hue, _saturation, _brightness - step, _alpha);
                e.Handled = true;
                break;

            case MacKey.PageUp:
                SetHsv((_hue + 10.0) % 360.0, _saturation, _brightness, _alpha);
                e.Handled = true;
                break;

            case MacKey.PageDown:
                SetHsv((_hue + 350.0) % 360.0, _saturation, _brightness, _alpha);
                e.Handled = true;
                break;
        }
    }

    /// <inheritdoc />
    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (!IsEnabled || !_isEditingHex || string.IsNullOrEmpty(e.Text))
            return;

        string incoming = e.Text;
        bool changed = false;

        for (int i = 0; i < incoming.Length; i++)
        {
            char c = incoming[i];
            if (c == '#')
            {
                if (_hexEditBuffer.Length == 0)
                {
                    _hexEditBuffer = "#";
                    changed = true;
                }
            }
            else if (IsHexChar(c))
            {
                int maxLen = _hexEditBuffer.StartsWith("#", StringComparison.Ordinal) ? 9 : 8;
                if (_hexEditBuffer.Length < maxLen)
                {
                    _hexEditBuffer += char.ToUpperInvariant(c);
                    changed = true;
                }
            }
        }

        if (changed)
        {
            if (MacColorSpaceMath.TryParseHex(_hexEditBuffer, out MacColor liveParsed) &&
                GetHexDigitCount(_hexEditBuffer) is 6 or 8)
            {
                ApplyColorCore(liveParsed, raiseEvent: true, preserveHexBuffer: true);
            }
            InvalidateVisual();
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    public override void OnFocusChanged(bool isFocused)
    {
        if (!isFocused && _isEditingHex)
        {
            CommitHexEditIfActive();
        }

        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float panelW = float.IsInfinity(availableSize.Width)
            ? DefaultPanelWidth
            : Math.Max(200f, Math.Min(availableSize.Width, 360f));

        float innerW = Math.Max(140f, panelW - Padding.Horizontal);

        float height = Padding.Top + SpectrumHeight + SectionGap + SliderRowHeight;

        if (_showAlphaSlider)
        {
            height += 6f + SliderRowHeight;
        }

        height += SectionGap + ReadoutRowHeight;

        if (_showApplePresets && _presetSwatches.Count > 0)
        {
            int perRow = Math.Max(1, (int)Math.Floor((innerW + SwatchGap) / (SwatchSize + SwatchGap)));
            int rows = (_presetSwatches.Count + perRow - 1) / perRow;
            float presetsH = rows * SwatchSize + Math.Max(0, rows - 1) * SwatchGap;
            height += SectionGap + 1f + 8f + presetsH;
        }

        height += Padding.Bottom;
        return new MacSize(panelW, height);
    }

    /// <inheritdoc />
    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;

        // 1. Optional standalone macOS panel container chrome
        if (_showContainerChrome)
        {
            DrawPanelContainer(canvas, theme);
        }

        PanelLayout layout = ComputeLayout(Bounds);

        // 2. 2D Saturation × Brightness gradient spectrum square + crosshair reticle
        DrawSpectrumSquare(canvas, layout.SpectrumRect, theme);

        // 3. Rainbow Hue slider bar + elevated circular thumb
        DrawHueSlider(canvas, layout.HueTrackRect, theme);

        // 4. Checkerboard Alpha slider bar + elevated circular thumb
        if (_showAlphaSlider && !layout.AlphaTrackRect.IsEmpty)
        {
            DrawAlphaSlider(canvas, layout.AlphaTrackRect, theme);
        }

        // 5. Live preview swatch + Hex & OKLCH readouts
        DrawPreviewAndReadouts(canvas, layout, theme);

        // 6. Clickable Apple preset swatch row
        if (_showApplePresets && layout.PresetRects.Length > 0)
        {
            DrawPresetSwatches(canvas, layout, theme);
        }
    }

    private void DrawPanelContainer(IMacCanvas canvas, MacTheme theme)
    {
        float radius = theme.CardCornerRadius;
        MacCornerRadius corner = new(radius);

        if (IsFocused && IsEnabled)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                radius,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: true);
        }

        canvas.DrawShadow(Bounds, corner, theme.CardShadow, squircle: true);

        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(Bounds, corner, theme.CardGlass, squircle: true);
            canvas.DrawRoundRect(
                Bounds,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(theme.CardGlass.SpecularBorderColor),
                strokeWidth: theme.CardGlass.BorderThickness,
                squircle: true);
        }
        else
        {
            canvas.DrawRoundRect(
                Bounds,
                corner,
                new MacSolidBrush(ApplyElementOpacity(theme.CardBackground)),
                stroke: ApplyElementOpacity(theme.BorderMid),
                strokeWidth: 0.9f,
                squircle: true);

            if (theme.IsDark)
            {
                MacButtonChrome.DrawInnerSpecularRim(
                    canvas,
                    Bounds,
                    corner,
                    ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.10)),
                    0.75f,
                    squircle: true,
                    insetAmount: 0.8f);
            }
        }
    }

    private void DrawSpectrumSquare(IMacCanvas canvas, MacRect rect, MacTheme theme)
    {
        if (rect.IsEmpty)
            return;

        float radius = 8f;
        MacCornerRadius corner = new(radius);
        MacColor pureHue = MacColorSpaceMath.HsvToRgb(_hue, 1.0, 1.0, 255);

        canvas.Save();
        try
        {
            canvas.ClipRoundRect(rect, corner, squircle: true);

            // Pass 1: Horizontal White (S=0) -> Pure Hue (S=1)
            canvas.DrawRect(
                rect,
                MacLinearGradientBrush.Horizontal(
                    ApplyElementOpacity(MacColor.White),
                    ApplyElementOpacity(pureHue)));

            // Pass 2: Vertical Transparent Black (V=1) -> Solid Black (V=0)
            // SRC-over compositing yields exact HSV: V * (1 - S + S * HueRGB)
            canvas.DrawRect(
                rect,
                MacLinearGradientBrush.Vertical(
                    MacColor.FromArgb(0, 0, 0, 0),
                    ApplyElementOpacity(MacColor.Black)));
        }
        finally
        {
            canvas.Restore();
        }

        // Subtle inner rim for crisp separation over light/dark backgrounds
        canvas.DrawRoundRect(
            rect,
            corner,
            fill: null,
            stroke: ApplyElementOpacity(theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.18)
                : MacColor.FromRgba(0, 0, 0, 0.16)),
            strokeWidth: 0.85f,
            squircle: true);

        // Draggable white/black-ringed crosshair reticle
        float rx = rect.X + (float)(_saturation * rect.Width);
        float ry = rect.Y + (float)((1.0 - _brightness) * rect.Height);
        rx = MathHelper.Clamp(rx, rect.Left, rect.Right);
        ry = MathHelper.Clamp(ry, rect.Top, rect.Bottom);

        float reticleDia = _dragRegion == DragRegion.Spectrum ? 16f : 14f;
        float halfDia = reticleDia * 0.5f;
        MacRect reticleRect = new(rx - halfDia, ry - halfDia, reticleDia, reticleDia);
        MacColor opaqueLive = _selectedColor.WithAlpha(255);

        // Subtle shadow halo under reticle
        canvas.DrawEllipse(
            reticleRect.Inflate(1.2f, 1.2f).Offset(0f, 0.8f),
            fill: null,
            stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, 0.32)),
            strokeWidth: 1.5f);

        // Outer black contrast ring
        canvas.DrawEllipse(
            reticleRect.Inflate(0.9f, 0.9f),
            fill: null,
            stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, 0.72)),
            strokeWidth: 1.15f);

        // Crisp white ring + live color center core
        canvas.DrawEllipse(
            reticleRect,
            new MacSolidBrush(ApplyElementOpacity(opaqueLive)),
            stroke: ApplyElementOpacity(MacColor.White),
            strokeWidth: 2.15f);

        // Subtle inner dark hairline so white ring stands out over pure white corner
        canvas.DrawEllipse(
            reticleRect.Deflate(2.1f),
            fill: null,
            stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, 0.25)),
            strokeWidth: 0.75f);

        // Precision micro crosshair ticks outside reticle
        float tickInner = halfDia + 1.8f;
        float tickOuter = halfDia + 4.2f;
        MacColor tickColor = ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.78));
        canvas.DrawLine(new MacPoint(rx - tickOuter, ry), new MacPoint(rx - tickInner, ry), tickColor, 1f, roundCap: true);
        canvas.DrawLine(new MacPoint(rx + tickInner, ry), new MacPoint(rx + tickOuter, ry), tickColor, 1f, roundCap: true);
        canvas.DrawLine(new MacPoint(rx, ry - tickOuter), new MacPoint(rx, ry - tickInner), tickColor, 1f, roundCap: true);
        canvas.DrawLine(new MacPoint(rx, ry + tickInner), new MacPoint(rx, ry + tickOuter), tickColor, 1f, roundCap: true);
    }

    private void DrawHueSlider(IMacCanvas canvas, MacRect trackRect, MacTheme theme)
    {
        if (trackRect.IsEmpty)
            return;

        MacCornerRadius pillCorner = new(trackRect.Height * 0.5f);
        MacGradientStop[] stops = ApplyStopsOpacity(RainbowHueStops);

        canvas.DrawRoundRect(
            trackRect,
            pillCorner,
            new MacLinearGradientBrush(new MacPoint(0f, 0.5f), new MacPoint(1f, 0.5f), stops),
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 0.75f,
            squircle: false);

        float t = MathHelper.Clamp((float)(_hue / 360.0), 0f, 1f);
        float thumbCenterX = trackRect.X + t * trackRect.Width;
        float thumbCenterY = trackRect.CenterY;
        MacColor pureHue = MacColorSpaceMath.HsvToRgb(_hue, 1.0, 1.0, 255);

        DrawSliderThumb(canvas, thumbCenterX, thumbCenterY, pureHue, showCheckerboard: false, theme, isActive: _dragRegion == DragRegion.Hue);
    }

    private void DrawAlphaSlider(IMacCanvas canvas, MacRect trackRect, MacTheme theme)
    {
        if (trackRect.IsEmpty)
            return;

        MacCornerRadius pillCorner = new(trackRect.Height * 0.5f);

        canvas.Save();
        try
        {
            canvas.ClipRoundRect(trackRect, pillCorner, squircle: false);

            MacColorSpaceMath.DrawCheckerboard(canvas, trackRect, cellSize: 4.5f, theme.IsDark, EffectiveOpacity);

            MacColor startColor = _selectedColor.WithAlpha(0);
            MacColor endColor = ApplyElementOpacity(_selectedColor.WithAlpha(255));
            canvas.DrawRect(trackRect, MacLinearGradientBrush.Horizontal(startColor, endColor));
        }
        finally
        {
            canvas.Restore();
        }

        canvas.DrawRoundRect(
            trackRect,
            pillCorner,
            fill: null,
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 0.75f,
            squircle: false);

        float t = MathHelper.Clamp((float)_alpha, 0f, 1f);
        float thumbCenterX = trackRect.X + t * trackRect.Width;
        float thumbCenterY = trackRect.CenterY;

        DrawSliderThumb(canvas, thumbCenterX, thumbCenterY, _selectedColor, showCheckerboard: true, theme, isActive: _dragRegion == DragRegion.Alpha);
    }

    private void DrawSliderThumb(
        IMacCanvas canvas,
        float cx,
        float cy,
        MacColor innerColor,
        bool showCheckerboard,
        MacTheme theme,
        bool isActive)
    {
        float dia = isActive ? SliderThumbDiameter + 1.5f : SliderThumbDiameter;
        float half = dia * 0.5f;
        MacRect thumbRect = new(cx - half, cy - half, dia, dia);
        MacCornerRadius circleCorner = new(half);

        canvas.DrawShadow(
            thumbRect,
            circleCorner,
            new MacBoxShadow(0f, 1.5f, 4f, 0f, ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.50 : 0.28))),
            squircle: false);

        // Crisp white outer collar
        canvas.DrawEllipse(
            thumbRect,
            new MacSolidBrush(ApplyElementOpacity(MacColor.White)),
            stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.45 : 0.22)),
            strokeWidth: 0.85f);

        // Inner color jewel
        MacRect innerRect = thumbRect.Deflate(2.5f);
        if (!innerRect.IsEmpty)
        {
            if (showCheckerboard && innerColor.A < 255)
            {
                canvas.Save();
                try
                {
                    canvas.ClipRoundRect(innerRect, new MacCornerRadius(innerRect.Width * 0.5f), squircle: false);
                    MacColorSpaceMath.DrawCheckerboard(canvas, innerRect, cellSize: 3.5f, theme.IsDark, EffectiveOpacity);
                    canvas.DrawEllipse(innerRect, new MacSolidBrush(ApplyElementOpacity(innerColor)));
                }
                finally
                {
                    canvas.Restore();
                }
            }
            else
            {
                canvas.DrawEllipse(innerRect, new MacSolidBrush(ApplyElementOpacity(innerColor)));
            }

            canvas.DrawEllipse(
                innerRect,
                fill: null,
                stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, 0.14)),
                strokeWidth: 0.65f);
        }
    }

    private void DrawPreviewAndReadouts(IMacCanvas canvas, PanelLayout layout, MacTheme theme)
    {
        // Live preview swatch
        MacRect swatch = layout.PreviewSwatchRect;
        if (!swatch.IsEmpty)
        {
            MacCornerRadius swatchCorner = new(8f);

            canvas.Save();
            try
            {
                canvas.ClipRoundRect(swatch, swatchCorner, squircle: true);
                if (_selectedColor.A < 255)
                {
                    MacColorSpaceMath.DrawCheckerboard(canvas, swatch, cellSize: 5f, theme.IsDark, EffectiveOpacity);
                }
                canvas.DrawRect(swatch, new MacSolidBrush(ApplyElementOpacity(_selectedColor)));
            }
            finally
            {
                canvas.Restore();
            }

            // Subtle top gloss bevel
            MacRect gloss = swatch.Deflate(1f);
            if (!gloss.IsEmpty)
            {
                canvas.DrawRoundRect(
                    gloss,
                    new MacCornerRadius(7f),
                    fill: null,
                    stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.16 : 0.34)),
                    strokeWidth: 0.75f,
                    squircle: true);
            }

            canvas.DrawRoundRect(
                swatch,
                swatchCorner,
                fill: null,
                stroke: ApplyElementOpacity(theme.BorderMid),
                strokeWidth: 0.9f,
                squircle: true);
        }

        // Hex readout chip (+ opacity percentage badge)
        MacRect hexRect = layout.HexChipRect;
        if (!hexRect.IsEmpty)
        {
            MacCornerRadius chipCorner = new(5.5f);
            MacColor chipBg = _isEditingHex
                ? theme.InputBackground
                : _isHexChipHovered
                    ? theme.ControlHoverBackground
                    : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.08) : MacColor.FromRgba(0, 0, 0, 0.05));

            MacColor chipBorder = _isEditingHex
                ? theme.AccentColor.WithOpacity(0.85)
                : theme.BorderLow;

            canvas.DrawRoundRect(
                hexRect,
                chipCorner,
                new MacSolidBrush(ApplyElementOpacity(chipBg)),
                stroke: ApplyElementOpacity(chipBorder),
                strokeWidth: _isEditingHex ? 1.1f : 0.75f,
                squircle: true);

            string hexText = _isEditingHex
                ? (_hexEditBuffer.Length == 0 ? "#" : _hexEditBuffer)
                : FormatHexDisplay(_selectedColor);

            MacTextStyle hexStyle = theme.Typography.Subheadline with
            {
                FontSize = 11.5f,
                Weight = MacFontWeight.SemiBold,
                Color = ApplyElementOpacity(theme.LabelColor),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };

            MacRect textPad = hexRect.Deflate(new MacThickness(7f, 0f));
            canvas.DrawText(hexText, textPad, hexStyle);

            if (_showAlphaSlider && !_isEditingHex)
            {
                int pct = (int)Math.Round(_alpha * 100.0);
                string alphaText = string.Format(CultureInfo.InvariantCulture, "{0}%", pct);
                MacTextStyle alphaStyle = hexStyle with
                {
                    FontSize = 10.5f,
                    Weight = MacFontWeight.Medium,
                    Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                    Alignment = MacTextAlignment.End
                };
                canvas.DrawText(alphaText, textPad, alphaStyle);
            }
        }

        // OKLCH perceptual readout (L / C / H)
        if (_showOklchReadout && !layout.OklchRect.IsEmpty)
        {
            OklchColor oklch = OklchColorMath.RgbToOklch(_selectedColor);
            string oklchText = string.Format(
                CultureInfo.InvariantCulture,
                "OKLCH  L {0:0.00}  C {1:0.00}  H {2:0}°",
                oklch.L,
                oklch.C,
                Math.Round(oklch.H));

            MacTextStyle oklchStyle = theme.Typography.Caption1 with
            {
                FontSize = 10f,
                Weight = MacFontWeight.Regular,
                Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            canvas.DrawText(oklchText, layout.OklchRect, oklchStyle);
        }
    }

    private void DrawPresetSwatches(IMacCanvas canvas, PanelLayout layout, MacTheme theme)
    {
        if (layout.DividerY > 0f)
        {
            canvas.DrawLine(
                new MacPoint(layout.InnerRect.Left, layout.DividerY),
                new MacPoint(layout.InnerRect.Right, layout.DividerY),
                ApplyElementOpacity(theme.SeparatorColor),
                strokeWidth: 0.85f,
                roundCap: false);
        }

        for (int i = 0; i < layout.PresetRects.Length; i++)
        {
            MacRect swatchRect = layout.PresetRects[i];
            MacColor preset = _presetSwatches[i];
            bool isSelected = preset == _selectedColor;
            bool isHovered = i == _hoveredPresetIndex;

            MacRect drawRect = isHovered ? swatchRect.Inflate(0.85f, 0.85f) : swatchRect;
            float radius = drawRect.Width * 0.30f;
            MacCornerRadius corner = new(radius);

            if (isSelected)
            {
                canvas.DrawRoundRect(
                    drawRect.Inflate(2f, 2f),
                    new MacCornerRadius(radius + 2f),
                    fill: null,
                    stroke: ApplyElementOpacity(theme.AccentColor),
                    strokeWidth: 1.6f,
                    squircle: true);
            }

            canvas.Save();
            try
            {
                canvas.ClipRoundRect(drawRect, corner, squircle: true);
                if (preset.A < 255)
                {
                    MacColorSpaceMath.DrawCheckerboard(canvas, drawRect, cellSize: 4f, theme.IsDark, EffectiveOpacity);
                }
                canvas.DrawRect(drawRect, new MacSolidBrush(ApplyElementOpacity(preset)));
            }
            finally
            {
                canvas.Restore();
            }

            MacColor rimColor = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, isHovered ? 0.36 : 0.20)
                : MacColor.FromRgba(0, 0, 0, isHovered ? 0.32 : 0.16);

            canvas.DrawRoundRect(
                drawRect,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(rimColor),
                strokeWidth: 0.8f,
                squircle: true);
        }
    }

    private void ApplyColorCore(MacColor color, bool raiseEvent, bool preserveHexBuffer = false)
    {
        bool changed = _selectedColor != color;
        (double h, double s, double v) = MacColorSpaceMath.RgbToHsv(color);

        // Preserve existing hue for achromatic colors (black/white/gray) so the Hue slider stays stable
        if (s > 1e-6)
        {
            _hue = h;
        }
        if (v > 1e-6)
        {
            _saturation = s;
        }
        else
        {
            _saturation = 0.0;
        }

        _brightness = v;
        _alpha = color.A / 255.0;
        _selectedColor = color;

        if (!preserveHexBuffer)
        {
            _hexEditBuffer = FormatHexDisplay(_selectedColor);
        }

        InvalidateVisual();
        if (raiseEvent && changed)
        {
            ColorChanged?.Invoke(_selectedColor);
        }
    }

    private void UpdateSpectrumFromPoint(MacPoint point, MacRect spectrumRect)
    {
        if (spectrumRect.Width <= 0f || spectrumRect.Height <= 0f)
            return;

        double s = MathHelper.Clamp((point.X - spectrumRect.X) / (double)spectrumRect.Width, 0.0, 1.0);
        double v = MathHelper.Clamp(1.0 - (point.Y - spectrumRect.Y) / (double)spectrumRect.Height, 0.0, 1.0);
        SetHsv(_hue, s, v, _alpha);
    }

    private void UpdateHueFromPoint(MacPoint point, MacRect trackRect)
    {
        if (trackRect.Width <= 0f)
            return;

        double t = MathHelper.Clamp((point.X - trackRect.X) / (double)trackRect.Width, 0.0, 1.0);
        SetHsv(t * 360.0, _saturation, _brightness, _alpha);
    }

    private void UpdateAlphaFromPoint(MacPoint point, MacRect trackRect)
    {
        if (trackRect.Width <= 0f)
            return;

        double t = MathHelper.Clamp((point.X - trackRect.X) / (double)trackRect.Width, 0.0, 1.0);
        SetHsv(_hue, _saturation, _brightness, t);
    }

    private void CommitHexEditIfActive()
    {
        if (!_isEditingHex)
            return;

        _isEditingHex = false;
        if (!SetFromHex(_hexEditBuffer))
        {
            _hexEditBuffer = FormatHexDisplay(_selectedColor);
        }
        InvalidateVisual();
    }

    private IMacClipboard ResolveClipboard() =>
        MacWindowRoot.FindFor(this)?.Clipboard ?? _fallbackClipboard;

    private MacGradientStop[] ApplyStopsOpacity(MacGradientStop[] source)
    {
        float op = EffectiveOpacity;
        if (op >= 0.999f)
            return source;

        var copy = new MacGradientStop[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            copy[i] = new MacGradientStop(source[i].Offset, source[i].Color.MultiplyOpacity(op));
        }

        return copy;
    }

    private PanelLayout ComputeLayout(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return default;

        float y = inner.Y;
        float w = inner.Width;

        float fixedBelow = SectionGap + SliderRowHeight + SectionGap + ReadoutRowHeight;
        if (_showAlphaSlider)
            fixedBelow += 6f + SliderRowHeight;

        if (_showApplePresets && _presetSwatches.Count > 0)
        {
            int perRowMeasure = Math.Max(1, (int)Math.Floor((w + SwatchGap) / (SwatchSize + SwatchGap)));
            int rowCount = (_presetSwatches.Count + perRowMeasure - 1) / perRowMeasure;
            float presetsHeight = rowCount * SwatchSize + Math.Max(0, rowCount - 1) * SwatchGap;
            fixedBelow += SectionGap + 9f + presetsHeight;
        }

        float spectrumH = Math.Max(48f, inner.Height - fixedBelow);
        MacRect spectrumRect = new(inner.X, y, w, spectrumH);
        y += spectrumH + SectionGap;

        float thumbInset = SliderThumbDiameter * 0.5f;
        float trackW = Math.Max(16f, w - thumbInset * 2f);

        MacRect hueRow = new(inner.X, y, w, SliderRowHeight);
        MacRect hueTrack = new(
            inner.X + thumbInset,
            y + (SliderRowHeight - SliderTrackHeight) * 0.5f,
            trackW,
            SliderTrackHeight);
        y += SliderRowHeight;

        MacRect alphaRow = MacRect.Empty;
        MacRect alphaTrack = MacRect.Empty;
        if (_showAlphaSlider)
        {
            y += 6f;
            alphaRow = new MacRect(inner.X, y, w, SliderRowHeight);
            alphaTrack = new MacRect(
                inner.X + thumbInset,
                y + (SliderRowHeight - SliderTrackHeight) * 0.5f,
                trackW,
                SliderTrackHeight);
            y += SliderRowHeight;
        }

        y += SectionGap;

        MacRect previewRect = new(inner.X, y, ReadoutRowHeight, ReadoutRowHeight);
        float textX = previewRect.Right + 10f;
        float textW = Math.Max(0f, inner.Right - textX);

        MacRect hexChipRect = _showOklchReadout
            ? new MacRect(textX, y, textW, 20f)
            : new MacRect(textX, y + (ReadoutRowHeight - 22f) * 0.5f, textW, 22f);

        MacRect oklchRect = _showOklchReadout
            ? new MacRect(textX + 2f, y + 22f, Math.Max(0f, textW - 2f), 14f)
            : MacRect.Empty;

        y += ReadoutRowHeight;

        float dividerY = 0f;
        MacRect[] presetRects = Array.Empty<MacRect>();
        if (_showApplePresets && _presetSwatches.Count > 0)
        {
            y += SectionGap;
            dividerY = y;
            y += 9f;

            int count = _presetSwatches.Count;
            int perRow = Math.Max(1, (int)Math.Floor((w + SwatchGap) / (SwatchSize + SwatchGap)));
            float rowActualW = Math.Min(count, perRow) * SwatchSize + Math.Max(0, Math.Min(count, perRow) - 1) * SwatchGap;
            float startX = inner.X + Math.Max(0f, (w - rowActualW) * 0.5f);

            presetRects = new MacRect[count];
            for (int i = 0; i < count; i++)
            {
                int row = i / perRow;
                int col = i % perRow;
                float sx = startX + col * (SwatchSize + SwatchGap);
                float sy = y + row * (SwatchSize + SwatchGap);
                presetRects[i] = new MacRect(sx, sy, SwatchSize, SwatchSize);
            }
        }

        return new PanelLayout(
            inner,
            spectrumRect,
            hueRow,
            hueTrack,
            alphaRow,
            alphaTrack,
            previewRect,
            hexChipRect,
            oklchRect,
            dividerY,
            presetRects);
    }

    private static double NormalizeSliderHue(double hue)
    {
        if (double.IsNaN(hue) || double.IsInfinity(hue))
            return 0.0;

        if (Math.Abs(hue - 360.0) < 1e-6)
            return 360.0;

        double wrapped = hue % 360.0;
        if (wrapped < 0.0)
            wrapped += 360.0;
        return wrapped;
    }

    private static string FormatHexDisplay(MacColor color) =>
        color.A < 255
            ? color.ToHex(includeAlpha: true)
            : color.ToHex(includeAlpha: false);

    private static bool IsHexChar(char c) =>
        (c >= '0' && c <= '9') ||
        (c >= 'a' && c <= 'f') ||
        (c >= 'A' && c <= 'F');

    private static int GetHexDigitCount(string text)
    {
        int count = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (IsHexChar(text[i]))
                count++;
        }
        return count;
    }

    private readonly struct PanelLayout
    {
        public PanelLayout(
            MacRect innerRect,
            MacRect spectrumRect,
            MacRect hueRowRect,
            MacRect hueTrackRect,
            MacRect alphaRowRect,
            MacRect alphaTrackRect,
            MacRect previewSwatchRect,
            MacRect hexChipRect,
            MacRect oklchRect,
            float dividerY,
            MacRect[] presetRects)
        {
            InnerRect = innerRect;
            SpectrumRect = spectrumRect;
            HueRowRect = hueRowRect;
            HueTrackRect = hueTrackRect;
            AlphaRowRect = alphaRowRect;
            AlphaTrackRect = alphaTrackRect;
            PreviewSwatchRect = previewSwatchRect;
            HexChipRect = hexChipRect;
            OklchRect = oklchRect;
            DividerY = dividerY;
            PresetRects = presetRects;
        }

        public MacRect InnerRect { get; }
        public MacRect SpectrumRect { get; }
        public MacRect HueRowRect { get; }
        public MacRect HueTrackRect { get; }
        public MacRect AlphaRowRect { get; }
        public MacRect AlphaTrackRect { get; }
        public MacRect PreviewSwatchRect { get; }
        public MacRect HexChipRect { get; }
        public MacRect OklchRect { get; }
        public float DividerY { get; }
        public MacRect[] PresetRects { get; }
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Color Picker";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => FormatHexDisplay(_selectedColor);
}

/// <summary>
/// Convenience alias for <see cref="MacColorPicker"/> matching Apple/SwiftUI <c>ColorView</c> naming.
/// </summary>
public class MacColorView : MacColorPicker
{
    public MacColorView()
        : base()
    {
    }

    public MacColorView(MacColor initialColor)
        : base(initialColor)
    {
    }
}

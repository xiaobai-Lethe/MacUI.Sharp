using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Apple macOS dashed frosted file upload drop-zone card featuring a geometric dashed Squircle border,
/// SF-style iCloud upload glyph medallion, clickable browse trigger, drag-over accent illumination,
/// extension filtering, and removable file pill chips rendered below the drop zone.
/// </summary>
public class MacFileUploadDragger : MacElement
{
    private const float DefaultDropZoneHeight = 148f;
    private const float MinDropZoneHeight = 112f;
    private const float ChipAreaTopGap = 10f;
    private const float ChipHeight = 26f;
    private const float ChipGapX = 6f;
    private const float ChipGapY = 6f;
    private const float ChipIconSize = 12f;
    private const float ChipCloseSize = 15f;

    private readonly struct FileChipLayout
    {
        public readonly int FileIndex;
        public readonly string DisplayName;
        public readonly MacRect PillRect;
        public readonly MacRect CloseRect;

        public FileChipLayout(int fileIndex, string displayName, MacRect pillRect, MacRect closeRect)
        {
            FileIndex = fileIndex;
            DisplayName = displayName;
            PillRect = pillRect;
            CloseRect = closeRect;
        }
    }

    private readonly List<string> _files = new();
    private readonly List<FileChipLayout> _chipLayouts = new();

    private string? _title;
    private string? _subtitle;
    private string? _browseButtonText;
    private IReadOnlyList<string> _acceptedExtensions = Array.Empty<string>();
    private bool _isDragOver;

    private MacRect _dropZoneRect = MacRect.Empty;
    private MacRect _browsePillRect = MacRect.Empty;
    private bool _isDropZoneHovered;
    private bool _isDropZonePressed;
    private int _hoveredCloseChipIndex = -1;
    private int _pressedCloseChipIndex = -1;

    public event Action<IReadOnlyList<string>>? FilesAdded;
    public event Action<IReadOnlyList<string>>? FilesChanged;
    public event Action? BrowseClicked;

    public MacFileUploadDragger(
        string? title = null,
        string? subtitle = null)
    {
        if (!string.IsNullOrEmpty(title))
            _title = title!;
        if (!string.IsNullOrEmpty(subtitle))
            _subtitle = subtitle!;

        IsFocusable = true;
        AllowDrop = true;
        Cursor = MacCursorType.Hand;
    }

    public string Title
    {
        get => _title ?? MacLocalization.Current.Get("common.uploadPrompt", "Drop files here or click to browse");
        set
        {
            if (string.Equals(_title, value, StringComparison.Ordinal)) return;
            _title = value;
            InvalidateVisual();
        }
    }

    public string Subtitle
    {
        get => _subtitle ?? MacLocalization.Current.Get("common.uploadHint", "Supports PNG, JPG, PDF, and documents");
        set
        {
            if (string.Equals(_subtitle, value, StringComparison.Ordinal)) return;
            _subtitle = value;
            InvalidateVisual();
        }
    }

    public string BrowseButtonText
    {
        get => _browseButtonText ?? MacLocalization.Current.Get("common.browseFiles", "Browse Files\u2026");
        set
        {
            if (string.Equals(_browseButtonText, value, StringComparison.Ordinal)) return;
            _browseButtonText = value;
            InvalidateVisual();
        }
    }

    public IReadOnlyList<string> AcceptedExtensions
    {
        get => _acceptedExtensions;
        set
        {
            _acceptedExtensions = value ?? Array.Empty<string>();
            InvalidateVisual();
        }
    }

    public List<string> Files => _files;

    public bool IsDragOver
    {
        get => _isDragOver;
        set
        {
            if (_isDragOver == value) return;
            _isDragOver = value;
            InvalidateVisual();
        }
    }

    public void AddFiles(IEnumerable<string> files)
    {
        if (files == null)
            return;

        List<string>? added = null;
        foreach (string raw in files)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            string trimmed = raw.Trim();
            if (!IsExtensionAccepted(trimmed))
                continue;

            if (ContainsFile(trimmed))
                continue;

            _files.Add(trimmed);
            added ??= new List<string>();
            added.Add(trimmed);
        }

        if (added != null && added.Count > 0)
        {
            InvalidateMeasure();
            InvalidateVisual();
            FilesAdded?.Invoke(added.AsReadOnly());
            FilesChanged?.Invoke(_files.AsReadOnly());
        }
    }

    /// <summary>
    /// Handles OS file drag-and-drop onto this drop zone, adding all accepted dropped file paths
    /// and marking the drop event as handled.
    /// </summary>
    public override void OnFilesDropped(MacFileDropEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        IsDragOver = false;
        if (e.Files != null && e.Files.Count > 0)
        {
            AddFiles(e.Files);
            e.Handled = true;
        }
    }

    public override void OnDragEnter(MacDragEventArgs e)
    {
        if (!CanAcceptDrag(e))
        {
            IsDragOver = false;
            return;
        }

        e.Effects = MacDragDropEffects.Copy;
        e.Handled = true;
        IsDragOver = true;
    }

    public override void OnDragOver(MacDragEventArgs e)
    {
        if (!CanAcceptDrag(e))
        {
            IsDragOver = false;
            return;
        }

        e.Effects = MacDragDropEffects.Copy;
        e.Handled = true;
        IsDragOver = true;
    }

    public override void OnDragLeave()
    {
        IsDragOver = false;
    }

    public override void OnDrop(MacDragEventArgs e)
    {
        IsDragOver = false;
        if (e == null || !IsEnabled)
            return;

        if (e.Data.Files != null && e.Data.Files.Count > 0)
        {
            AddFiles(e.Data.Files);
            e.Effects = MacDragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private bool CanAcceptDrag(MacDragEventArgs? e)
    {
        if (e == null || !IsEnabled)
            return false;

        return (e.Data.Files != null && e.Data.Files.Count > 0) ||
               e.Data.ContainsFormat(MacDataFormats.Files) ||
               e.IsExternalOsDrag;
    }

    public bool RemoveFile(string file)
    {
        if (string.IsNullOrWhiteSpace(file))
            return false;

        int index = -1;
        for (int i = 0; i < _files.Count; i++)
        {
            if (string.Equals(_files[i], file, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
            return false;

        _files.RemoveAt(index);
        _hoveredCloseChipIndex = -1;
        _pressedCloseChipIndex = -1;
        InvalidateMeasure();
        InvalidateVisual();
        FilesChanged?.Invoke(_files.AsReadOnly());
        return true;
    }

    public void ClearFiles()
    {
        if (_files.Count == 0)
            return;

        _files.Clear();
        _hoveredCloseChipIndex = -1;
        _pressedCloseChipIndex = -1;
        InvalidateMeasure();
        InvalidateVisual();
        FilesChanged?.Invoke(_files.AsReadOnly());
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        UpdateLayoutCache();

        bool overZone = _dropZoneRect.Contains(e.Position);
        int hoverClose = HitTestChipCloseIndex(e.Position);

        bool changed = overZone != _isDropZoneHovered || hoverClose != _hoveredCloseChipIndex;
        _isDropZoneHovered = overZone;
        _hoveredCloseChipIndex = hoverClose;
        Cursor = overZone || hoverClose >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;

        if (changed)
            InvalidateVisual();
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        bool changed = _isDropZoneHovered || _hoveredCloseChipIndex >= 0;
        _isDropZoneHovered = false;
        _hoveredCloseChipIndex = -1;
        if (changed)
            InvalidateVisual();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        UpdateLayoutCache();

        int closeIdx = HitTestChipCloseIndex(e.Position);
        if (closeIdx >= 0)
        {
            _pressedCloseChipIndex = closeIdx;
            _isDropZonePressed = false;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (_dropZoneRect.Contains(e.Position))
        {
            _isDropZonePressed = true;
            _pressedCloseChipIndex = -1;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_isDropZonePressed && _pressedCloseChipIndex < 0)
            return;

        bool wasDropZone = _isDropZonePressed;
        int closeIdx = _pressedCloseChipIndex;
        _isDropZonePressed = false;
        _pressedCloseChipIndex = -1;
        e.Handled = true;
        InvalidateVisual();

        if (!IsEnabled)
            return;

        UpdateLayoutCache();

        if (closeIdx >= 0 && closeIdx < _files.Count)
        {
            int hitClose = HitTestChipCloseIndex(e.Position);
            if (hitClose == closeIdx)
            {
                RemoveFile(_files[closeIdx]);
            }
            return;
        }

        if (wasDropZone && _dropZoneRect.Contains(e.Position))
        {
            BrowseClicked?.Invoke();
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = _isDropZonePressed || _pressedCloseChipIndex >= 0;
        _isDropZonePressed = false;
        _pressedCloseChipIndex = -1;
        if (changed)
            InvalidateVisual();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (e.Key == MacKey.Enter || e.Key == MacKey.Space)
        {
            e.Handled = true;
            BrowseClicked?.Invoke();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float availW = float.IsInfinity(availableSize.Width) ? 380f : Math.Max(180f, availableSize.Width);
        float innerW = Math.Max(120f, availW - Padding.Horizontal);

        float chipsH = ComputeChipsTotalHeight(innerW);
        float totalH = DefaultDropZoneHeight + (chipsH > 0f ? ChipAreaTopGap + chipsH : 0f) + Padding.Vertical;
        return new MacSize(availW, totalH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
        UpdateLayoutCache();
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        UpdateLayoutCache();
        MacTheme theme = EffectiveTheme;
        MacRect zone = _dropZoneRect;
        if (zone.IsEmpty)
            return;

        float radius = theme.IsLiquidGlass ? 16f : 12f;
        MacCornerRadius corner = new(radius);

        // 1. Focus ring halo around the drop zone
        if (IsFocused && IsEnabled && ShowFocusRing)
        {
            canvas.DrawRoundRect(
                zone.Inflate(2.5f, 2.5f),
                new MacCornerRadius(radius + 2.5f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 3f,
                squircle: true);
        }

        // 2. Frosted drop-zone card fill (Liquid Glass backdrop blur or Sequoia subtle translucent card)
        if (theme.IsLiquidGlass)
        {
            MacColor tint = _isDragOver
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.18 : 0.10)
                : _isDropZonePressed
                    ? theme.ControlPressedBackground
                    : _isDropZoneHovered
                        ? theme.ControlHoverBackground
                        : theme.CardGlass.TintColor;

            MacBackdropBlurStyle glass = new(
                BlurRadius: 24f,
                TintColor: ApplyElementOpacity(tint),
                SpecularBorderColor: MacColor.Transparent,
                BorderThickness: 0f,
                NoiseOpacity: 0.018f,
                TopSpecularHighlight: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.22 : 0.78)));

            canvas.DrawBackdropBlur(zone, corner, glass, squircle: true);
        }
        else
        {
            MacColor baseFill = _isDragOver
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.16 : 0.08)
                : _isDropZonePressed
                    ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.07) : MacColor.FromRgba(0, 0, 0, 0.045))
                    : _isDropZoneHovered
                        ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.045) : MacColor.FromRgba(0, 0, 0, 0.025))
                        : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.025) : MacColor.FromRgba(0, 0, 0, 0.015));

            canvas.DrawRoundRect(
                zone,
                corner,
                new MacSolidBrush(ApplyElementOpacity(baseFill)),
                squircle: true);
        }

        // 3. Crisp geometric dashed Squircle border
        MacColor dashColor = _isDragOver
            ? theme.AccentColor.WithOpacity(0.92)
            : _isDropZoneHovered || IsFocused
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.65 : 0.55)
                : theme.BorderHigh;

        MacVectorPath dashedBorder = MacInputHelpers.BuildDashedRoundRectPath(
            zone.Deflate(0.75f),
            Math.Max(0f, radius - 0.75f),
            dashLength: 7f,
            gapLength: 4.5f);

        canvas.DrawPath(
            dashedBorder,
            fill: null,
            stroke: ApplyElementOpacity(dashColor),
            strokeWidth: _isDragOver ? 1.85f : 1.35f,
            roundCap: true);

        // 4. Centered content stack: Cloud/upload medallion -> Title -> Subtitle -> Browse trigger pill
        float contentCenterX = zone.CenterX;
        float topY = zone.Y + Math.Max(12f, (zone.Height - 108f) * 0.5f);

        // 4a. Cloud upload icon medallion
        float medallionSize = 40f;
        MacRect medallionRect = new(contentCenterX - medallionSize * 0.5f, topY, medallionSize, medallionSize);
        MacColor medallionBg = _isDragOver
            ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.28 : 0.18)
            : theme.AccentColor.WithOpacity(theme.IsDark ? 0.16 : 0.10);

        canvas.DrawEllipse(
            medallionRect,
            new MacSolidBrush(ApplyElementOpacity(medallionBg)),
            stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(_isDragOver ? 0.45 : 0.18)),
            strokeWidth: 0.85f);

        MacRect glyphRect = medallionRect.Deflate(8.5f);
        MacColor glyphColor = _isDragOver ? theme.AccentLight : theme.AccentColor;
        MacInputHelpers.DrawCloudUploadGlyph(canvas, glyphRect, ApplyElementOpacity(glyphColor), 1.8f);

        // 4b. Title
        string title = Title;
        float titleY = medallionRect.Bottom + 8f;
        if (!string.IsNullOrEmpty(title))
        {
            MacTextStyle titleStyle = theme.Typography.GetStyle(
                MacTypographyRole.Headline,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 13f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            MacRect titleRect = new(zone.X + 16f, titleY, Math.Max(0f, zone.Width - 32f), 18f);
            canvas.DrawText(title, titleRect, titleStyle);
        }

        // 4c. Subtitle
        string subtitle = Subtitle;
        float subtitleY = titleY + 19f;
        if (!string.IsNullOrEmpty(subtitle))
        {
            MacTextStyle subtitleStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 11.5f,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            MacRect subtitleRect = new(zone.X + 16f, subtitleY, Math.Max(0f, zone.Width - 32f), 16f);
            canvas.DrawText(subtitle, subtitleRect, subtitleStyle);
        }

        // 4d. Clickable Browse pill trigger
        string browseText = BrowseButtonText;
        if (!_browsePillRect.IsEmpty && !string.IsNullOrEmpty(browseText))
        {
            MacCornerRadius pillCorner = new(_browsePillRect.Height * 0.5f);
            MacColor pillFill = _isDropZonePressed
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.30 : 0.20)
                : _isDropZoneHovered || _isDragOver
                    ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.14)
                    : theme.AccentColor.WithOpacity(theme.IsDark ? 0.16 : 0.09);

            canvas.DrawRoundRect(
                _browsePillRect,
                pillCorner,
                new MacSolidBrush(ApplyElementOpacity(pillFill)),
                stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.40 : 0.28)),
                strokeWidth: 0.85f,
                squircle: false);

            MacTextStyle browseStyle = theme.Typography.GetStyle(
                MacTypographyRole.Callout,
                ApplyElementOpacity(theme.IsDark ? theme.AccentLight : theme.AccentColor),
                MacTextAlignment.Center) with
            {
                FontSize = 11.5f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            canvas.DrawText(browseText, _browsePillRect, browseStyle);
        }

        // 5. File pill chips below the drop zone
        for (int i = 0; i < _chipLayouts.Count; i++)
        {
            RenderFileChip(canvas, _chipLayouts[i], theme);
        }
    }

    private void RenderFileChip(IMacCanvas canvas, FileChipLayout chip, MacTheme theme)
    {
        if (chip.PillRect.IsEmpty)
            return;

        MacCornerRadius corner = new(chip.PillRect.Height * 0.5f);
        MacColor bg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.10)
            : MacColor.FromRgba(0, 0, 0, 0.055);

        canvas.DrawRoundRect(
            chip.PillRect,
            corner,
            new MacSolidBrush(ApplyElementOpacity(bg)),
            stroke: ApplyElementOpacity(theme.BorderLow),
            strokeWidth: 0.85f,
            squircle: false);

        // Leading mini document glyph
        float x = chip.PillRect.X + 8f;
        MacRect docRect = new(x, chip.PillRect.Y + (chip.PillRect.Height - ChipIconSize) * 0.5f, ChipIconSize, ChipIconSize);
        MacInputHelpers.DrawDocumentGlyph(canvas, docRect, ApplyElementOpacity(theme.SecondaryLabelColor), 1.35f);
        x = docRect.Right + 5f;

        // Filename label
        float textRight = chip.CloseRect.Left - 4f;
        if (textRight > x)
        {
            MacTextStyle chipStyle = BuildChipTextStyle(theme, ApplyElementOpacity(theme.LabelColor));
            canvas.DrawText(chip.DisplayName, new MacRect(x, chip.PillRect.Y, textRight - x, chip.PillRect.Height), chipStyle);
        }

        // Trailing circular remove (×) button
        bool closeHovered = _hoveredCloseChipIndex == chip.FileIndex;
        bool closePressed = _pressedCloseChipIndex == chip.FileIndex;

        if (closeHovered || closePressed)
        {
            MacColor closeBg = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, closePressed ? 0.28 : 0.18)
                : MacColor.FromRgba(0, 0, 0, closePressed ? 0.18 : 0.10);
            canvas.DrawEllipse(chip.CloseRect, new MacSolidBrush(ApplyElementOpacity(closeBg)));
        }

        MacRect crossRect = chip.CloseRect.Deflate(3.8f);
        MacColor crossColor = closeHovered || closePressed ? theme.LabelColor : theme.SecondaryLabelColor;
        MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Close, crossRect, ApplyElementOpacity(crossColor), 1.45f);
    }

    private void UpdateLayoutCache()
    {
        _chipLayouts.Clear();
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
        {
            _dropZoneRect = MacRect.Empty;
            _browsePillRect = MacRect.Empty;
            return;
        }

        float chipsH = ComputeChipsTotalHeight(inner.Width);
        float dropZoneH;
        if (_files.Count == 0)
        {
            dropZoneH = inner.Height;
        }
        else
        {
            float preferred = inner.Height - chipsH - ChipAreaTopGap;
            dropZoneH = MathHelper.Clamp(preferred, Math.Min(MinDropZoneHeight, inner.Height), Math.Min(DefaultDropZoneHeight, inner.Height));
        }

        _dropZoneRect = new MacRect(inner.X, inner.Y, inner.Width, Math.Max(0f, dropZoneH));

        // Browse pill position inside lower part of drop zone
        float topY = _dropZoneRect.Y + Math.Max(12f, (_dropZoneRect.Height - 108f) * 0.5f);
        float pillY = topY + 40f + 8f + 19f + 16f + 7f;
        float pillH = 22f;
        if (pillY + pillH <= _dropZoneRect.Bottom - 6f)
        {
            MacTextStyle browseStyle = EffectiveTheme.Typography.Callout with { FontSize = 11.5f, Weight = MacFontWeight.SemiBold };
            float textW = MacTextMetrics.MeasureSingleLineWidth(BrowseButtonText, browseStyle);
            float pillW = Math.Min(_dropZoneRect.Width - 24f, Math.Max(92f, textW + 24f));
            _browsePillRect = new MacRect(_dropZoneRect.CenterX - pillW * 0.5f, pillY, pillW, pillH);
        }
        else
        {
            _browsePillRect = MacRect.Empty;
        }

        if (_files.Count == 0)
            return;

        MacTheme theme = EffectiveTheme;
        MacTextStyle chipStyle = BuildChipTextStyle(theme, theme.LabelColor);
        float cursorX = inner.X;
        float cursorY = _dropZoneRect.Bottom + ChipAreaTopGap;
        float maxRowRight = inner.Right;

        for (int i = 0; i < _files.Count; i++)
        {
            string displayName = ExtractDisplayFileName(_files[i]);
            float textW = (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(displayName, chipStyle));
            float chipW = Math.Min(inner.Width, 8f + ChipIconSize + 5f + textW + 6f + ChipCloseSize + 5f);

            if (cursorX > inner.X && cursorX + chipW > maxRowRight + 0.5f)
            {
                cursorX = inner.X;
                cursorY += ChipHeight + ChipGapY;
            }

            MacRect pillRect = new(cursorX, cursorY, chipW, ChipHeight);
            MacRect closeRect = new(
                pillRect.Right - 5f - ChipCloseSize,
                pillRect.Y + (pillRect.Height - ChipCloseSize) * 0.5f,
                ChipCloseSize,
                ChipCloseSize);

            _chipLayouts.Add(new FileChipLayout(i, displayName, pillRect, closeRect));
            cursorX += chipW + ChipGapX;
        }
    }

    private float ComputeChipsTotalHeight(float availableWidth)
    {
        if (_files.Count == 0)
            return 0f;

        MacTheme theme = EffectiveTheme;
        MacTextStyle chipStyle = BuildChipTextStyle(theme, theme.LabelColor);
        float cursorX = 0f;
        int rows = 1;

        for (int i = 0; i < _files.Count; i++)
        {
            string displayName = ExtractDisplayFileName(_files[i]);
            float textW = (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(displayName, chipStyle));
            float chipW = Math.Min(availableWidth, 8f + ChipIconSize + 5f + textW + 6f + ChipCloseSize + 5f);

            if (cursorX > 0f && cursorX + chipW > availableWidth + 0.5f)
            {
                rows++;
                cursorX = chipW + ChipGapX;
            }
            else
            {
                cursorX += chipW + ChipGapX;
            }
        }

        return rows * ChipHeight + Math.Max(0, rows - 1) * ChipGapY;
    }

    private int HitTestChipCloseIndex(MacPoint point)
    {
        for (int i = 0; i < _chipLayouts.Count; i++)
        {
            if (_chipLayouts[i].CloseRect.Inflate(2.5f, 2.5f).Contains(point))
                return _chipLayouts[i].FileIndex;
        }

        return -1;
    }

    private bool ContainsFile(string candidate)
    {
        for (int i = 0; i < _files.Count; i++)
        {
            if (string.Equals(_files[i], candidate, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private bool IsExtensionAccepted(string filePath)
    {
        if (_acceptedExtensions.Count == 0)
            return true;

        string ext = NormalizeExtension(ExtractExtensionSafe(filePath));
        if (ext.Length == 0)
            return false;

        for (int i = 0; i < _acceptedExtensions.Count; i++)
        {
            string entry = _acceptedExtensions[i];
            if (string.IsNullOrWhiteSpace(entry))
                continue;

            string[] parts = entry.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int p = 0; p < parts.Length; p++)
            {
                string allowed = NormalizeExtension(parts[p]);
                if (allowed.Length == 0 || string.Equals(allowed, "*", StringComparison.Ordinal))
                    return true;

                if (string.Equals(ext, allowed, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    private static string NormalizeExtension(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        string trimmed = raw!.Trim();
        while (trimmed.Length > 0 && (trimmed[0] == '*' || trimmed[0] == '.'))
            trimmed = trimmed.Substring(1);

        return trimmed;
    }

    private static string ExtractExtensionSafe(string path)
    {
        if (string.IsNullOrEmpty(path))
            return string.Empty;

        int lastSep = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
        int lastDot = path.LastIndexOf('.');
        if (lastDot <= lastSep || lastDot >= path.Length - 1)
            return string.Empty;

        return path.Substring(lastDot);
    }

    private static string ExtractDisplayFileName(string path)
    {
        if (string.IsNullOrEmpty(path))
            return string.Empty;

        int lastSep = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
        if (lastSep >= 0 && lastSep < path.Length - 1)
            return path.Substring(lastSep + 1);

        return path;
    }

    private static MacTextStyle BuildChipTextStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Callout with
        {
            FontSize = 12f,
            Weight = MacFontWeight.Medium,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Button;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_title))
            return _title!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "File Upload";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() =>
        _files.Count == 1
            ? "1 file"
            : string.Format(CultureInfo.InvariantCulture, "{0} files", _files.Count);
}

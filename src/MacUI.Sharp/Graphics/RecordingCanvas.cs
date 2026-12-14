using System.Globalization;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Graphics;

/// <summary>
/// Captures a single drawing or state operation recorded by <see cref="RecordingCanvas"/>.
/// </summary>
public sealed record DrawRecord(string Command, MacRect Bounds, string? Detail = null, MacColor? Color = null);

/// <summary>
/// Captures a single arbitrary vector clip operation recorded via <see cref="IMacVectorCanvas.ClipPath"/>.
/// </summary>
public sealed record RecordedClipPath(
    MacRect Bounds,
    int CommandCount,
    MacPathFillRule FillRule,
    MacVectorPath? Path);

/// <summary>
/// Captures a styled vector path draw operation recorded via <see cref="IMacVectorCanvas.DrawPath"/>.
/// </summary>
public sealed record RecordedStyledPath(
    MacRect Bounds,
    int CommandCount,
    MacPathFillRule FillRule,
    MacBrush? Fill,
    MacStrokeStyle? StrokeStyle,
    MacVectorPath? Path);

/// <summary>
/// Captures a blend-mode compositing layer recorded via <see cref="IMacVectorCanvas.SaveLayer"/>.
/// </summary>
public sealed record RecordedBlendLayer(
    float Opacity,
    MacBlendMode BlendMode,
    MacRect Bounds,
    int Depth);

/// <summary>
/// Headless, deterministic <see cref="IMacCanvas"/> and <see cref="IMacVectorCanvas"/> implementation
/// that records every draw, clip, transform, and compositing call for automated layout verification,
/// rendering assertions, and visual regression unit tests.
/// </summary>
public sealed class RecordingCanvas : IMacCanvas, IMacVectorCanvas
{
    private readonly List<DrawRecord> _records = new();
    private readonly List<RecordedClipPath> _clippedPaths = new();
    private readonly List<RecordedStyledPath> _styledPathDraws = new();
    private readonly List<MacMatrix2D> _concatenatedMatrices = new();
    private readonly List<RecordedBlendLayer> _blendLayers = new();

    public IReadOnlyList<DrawRecord> Records => _records;

    public IReadOnlyList<RecordedClipPath> ClippedPaths => _clippedPaths;

    public IReadOnlyList<RecordedStyledPath> StyledPathDraws => _styledPathDraws;

    public IReadOnlyList<MacMatrix2D> ConcatenatedMatrices => _concatenatedMatrices;

    public IReadOnlyList<RecordedBlendLayer> BlendLayers => _blendLayers;

    public int SaveDepth { get; private set; }

    public int PathDrawCount { get; private set; }

    public int ClipPathCount => _clippedPaths.Count;

    public int StyledPathDrawCount => _styledPathDraws.Count;

    public int ConcatMatrixCount => _concatenatedMatrices.Count;

    public int BlendLayerCount => _blendLayers.Count;

    public void Reset()
    {
        _records.Clear();
        _clippedPaths.Clear();
        _styledPathDraws.Clear();
        _concatenatedMatrices.Clear();
        _blendLayers.Clear();
        SaveDepth = 0;
        PathDrawCount = 0;
    }

    /// <summary>
    /// Returns all recorded entries whose <see cref="DrawRecord.Command"/> matches <paramref name="command"/>.
    /// </summary>
    public IReadOnlyList<DrawRecord> GetRecords(string command)
    {
        if (string.IsNullOrEmpty(command))
            return Array.Empty<DrawRecord>();

        List<DrawRecord>? matches = null;
        for (int i = 0; i < _records.Count; i++)
        {
            if (string.Equals(_records[i].Command, command, StringComparison.Ordinal))
            {
                matches ??= new List<DrawRecord>();
                matches.Add(_records[i]);
            }
        }

        if (matches is null)
            return Array.Empty<DrawRecord>();

        return matches;
    }

    public bool HasCommand(string command)
    {
        if (string.IsNullOrEmpty(command))
            return false;

        for (int i = 0; i < _records.Count; i++)
        {
            if (string.Equals(_records[i].Command, command, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    public int CountCommands(string command)
    {
        if (string.IsNullOrEmpty(command))
            return 0;

        int count = 0;
        for (int i = 0; i < _records.Count; i++)
        {
            if (string.Equals(_records[i].Command, command, StringComparison.Ordinal))
                count++;
        }

        return count;
    }

    public void Save()
    {
        SaveDepth++;
        _records.Add(new DrawRecord(
            nameof(Save),
            MacRect.Empty,
            string.Format(CultureInfo.InvariantCulture, "depth={0}", SaveDepth)));
    }

    public void SaveLayer(float opacity, MacRect? bounds = null)
    {
        SaveDepth++;
        float clamped = ClampOpacity(opacity);
        _records.Add(new DrawRecord(
            nameof(SaveLayer),
            bounds ?? MacRect.Empty,
            string.Format(CultureInfo.InvariantCulture, "opacity={0:0.###},depth={1}", clamped, SaveDepth)));
    }

    public void SaveLayer(float opacity, MacBlendMode blendMode, MacRect? bounds = null)
    {
        SaveDepth++;
        float clamped = ClampOpacity(opacity);
        MacRect resolvedBounds = bounds ?? MacRect.Empty;

        _blendLayers.Add(new RecordedBlendLayer(clamped, blendMode, resolvedBounds, SaveDepth));
        _records.Add(new DrawRecord(
            nameof(SaveLayer),
            resolvedBounds,
            string.Format(
                CultureInfo.InvariantCulture,
                "opacity={0:0.###},blendMode={1},depth={2}",
                clamped,
                blendMode,
                SaveDepth)));
    }

    public void Restore()
    {
        if (SaveDepth > 0)
            SaveDepth--;

        _records.Add(new DrawRecord(
            nameof(Restore),
            MacRect.Empty,
            string.Format(CultureInfo.InvariantCulture, "depth={0}", SaveDepth)));
    }

    public void Translate(float dx, float dy)
    {
        _records.Add(new DrawRecord(
            nameof(Translate),
            new MacRect(dx, dy, 0f, 0f),
            string.Format(CultureInfo.InvariantCulture, "dx={0:0.##},dy={1:0.##}", dx, dy)));
    }

    public void Scale(float sx, float sy)
    {
        _records.Add(new DrawRecord(
            nameof(Scale),
            new MacRect(sx, sy, 0f, 0f),
            string.Format(CultureInfo.InvariantCulture, "sx={0:0.##},sy={1:0.##}", sx, sy)));
    }

    public void Rotate(float degrees, float cx = 0f, float cy = 0f)
    {
        _records.Add(new DrawRecord(
            nameof(Rotate),
            new MacRect(cx, cy, 0f, 0f),
            string.Format(CultureInfo.InvariantCulture, "deg={0:0.##}", degrees)));
    }

    public void ConcatMatrix(MacMatrix2D matrix)
    {
        _concatenatedMatrices.Add(matrix);
        _records.Add(new DrawRecord(
            nameof(ConcatMatrix),
            new MacRect(matrix.OffsetX, matrix.OffsetY, 0f, 0f),
            string.Format(
                CultureInfo.InvariantCulture,
                "m11={0:0.###},m12={1:0.###},m21={2:0.###},m22={3:0.###},tx={4:0.###},ty={5:0.###}",
                matrix.M11,
                matrix.M12,
                matrix.M21,
                matrix.M22,
                matrix.OffsetX,
                matrix.OffsetY)));
    }

    public void ClipRect(MacRect rect)
    {
        _records.Add(new DrawRecord(nameof(ClipRect), rect));
    }

    public void ClipRoundRect(MacRect rect, MacCornerRadius radius, bool squircle = true)
    {
        _records.Add(new DrawRecord(
            nameof(ClipRoundRect),
            rect,
            string.Format(CultureInfo.InvariantCulture, "r={0:0.##},squircle={1}", radius.MaxRadius, squircle)));
    }

    public void ClipPath(MacVectorPath path)
    {
        MacRect bounds = ComputePathBounds(path);
        int commandCount = path?.Commands.Count ?? 0;
        MacPathFillRule fillRule = path?.FillRule ?? MacPathFillRule.NonZero;

        _clippedPaths.Add(new RecordedClipPath(bounds, commandCount, fillRule, path));
        _records.Add(new DrawRecord(
            nameof(ClipPath),
            bounds,
            string.Format(CultureInfo.InvariantCulture, "commands={0},fillRule={1}", commandCount, fillRule)));
    }

    public void Clear(MacColor color)
    {
        _records.Add(new DrawRecord(nameof(Clear), MacRect.Empty, null, color));
    }

    public void DrawRect(MacRect rect, MacBrush? fill, MacColor? stroke = null, float strokeWidth = 1f)
    {
        _records.Add(new DrawRecord(
            nameof(DrawRect),
            rect,
            stroke.HasValue
                ? string.Format(CultureInfo.InvariantCulture, "strokeWidth={0:0.##}", strokeWidth)
                : null,
            ExtractPrimaryColor(fill, stroke)));
    }

    public void DrawRoundRect(
        MacRect rect,
        MacCornerRadius radius,
        MacBrush? fill,
        MacColor? stroke = null,
        float strokeWidth = 1f,
        bool squircle = true)
    {
        _records.Add(new DrawRecord(
            nameof(DrawRoundRect),
            rect,
            string.Format(CultureInfo.InvariantCulture, "r={0:0.##},squircle={1}", radius.MaxRadius, squircle),
            ExtractPrimaryColor(fill, stroke)));
    }

    public void DrawEllipse(MacRect bounds, MacBrush? fill, MacColor? stroke = null, float strokeWidth = 1f)
    {
        _records.Add(new DrawRecord(
            nameof(DrawEllipse),
            bounds,
            stroke.HasValue
                ? string.Format(CultureInfo.InvariantCulture, "strokeWidth={0:0.##}", strokeWidth)
                : null,
            ExtractPrimaryColor(fill, stroke)));
    }

    public void DrawLine(MacPoint start, MacPoint end, MacColor color, float strokeWidth = 1f, bool roundCap = true)
    {
        float minX = Math.Min(start.X, end.X);
        float minY = Math.Min(start.Y, end.Y);
        float maxX = Math.Max(start.X, end.X);
        float maxY = Math.Max(start.Y, end.Y);

        _records.Add(new DrawRecord(
            nameof(DrawLine),
            new MacRect(minX, minY, maxX - minX, maxY - minY),
            string.Format(CultureInfo.InvariantCulture, "w={0:0.##},roundCap={1}", strokeWidth, roundCap),
            color));
    }

    public void DrawPath(
        MacVectorPath path,
        MacBrush? fill,
        MacColor? stroke = null,
        float strokeWidth = 1f,
        bool roundCap = true)
    {
        MacRect bounds = ComputePathBounds(path);
        int commandCount = path?.Commands.Count ?? 0;

        PathDrawCount++;
        _records.Add(new DrawRecord(
            nameof(DrawPath),
            bounds,
            string.Format(CultureInfo.InvariantCulture, "commands={0},w={1:0.##},roundCap={2}", commandCount, strokeWidth, roundCap),
            ExtractPrimaryColor(fill, stroke)));
    }

    public void DrawPath(MacVectorPath path, MacBrush? fill, MacStrokeStyle? strokeStyle)
    {
        MacRect bounds = ComputePathBounds(path);
        int commandCount = path?.Commands.Count ?? 0;
        MacPathFillRule fillRule = path?.FillRule ?? MacPathFillRule.NonZero;

        PathDrawCount++;
        _styledPathDraws.Add(new RecordedStyledPath(bounds, commandCount, fillRule, fill, strokeStyle, path));
        _records.Add(new DrawRecord(
            nameof(DrawPath),
            bounds,
            FormatStyledPathDetail(commandCount, fillRule, fill, strokeStyle),
            ExtractPrimaryColor(fill, strokeStyle?.Brush)));
    }

    public void DrawShadow(MacRect rect, MacCornerRadius radius, MacBoxShadow shadow, bool squircle = true)
    {
        _records.Add(new DrawRecord(
            nameof(DrawShadow),
            rect,
            string.Format(CultureInfo.InvariantCulture, "blur={0:0.##},inset={1},squircle={2}", shadow.BlurRadius, shadow.IsInset, squircle),
            shadow.Color));
    }

    public void DrawBackdropBlur(
        MacRect rect,
        MacCornerRadius radius,
        MacBackdropBlurStyle blurStyle,
        bool squircle = true)
    {
        _records.Add(new DrawRecord(
            nameof(DrawBackdropBlur),
            rect,
            string.Format(CultureInfo.InvariantCulture, "blur={0:0.##},squircle={1}", blurStyle.BlurRadius, squircle),
            blurStyle.TintColor));
    }

    public MacSize MeasureText(string text, MacTextStyle style, float maxWidth = float.PositiveInfinity)
    {
        float fontSize = style.FontSize > 0f ? style.FontSize : 13f;
        float lineHeight = style.LineHeight > 0f ? style.LineHeight : fontSize * 1.25f;

        if (string.IsNullOrEmpty(text))
            return new MacSize(0f, lineHeight);

        float weightScale = style.Weight >= MacFontWeight.SemiBold ? 1.04f : 1.0f;
        bool canWrap = style.WordWrap && !float.IsInfinity(maxWidth) && !float.IsNaN(maxWidth) && maxWidth > 0f;

        float maxLineWidth = 0f;
        float currentLineWidth = 0f;
        int lineCount = 1;
        int charsOnLine = 0;

        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch == '\r')
                continue;

            if (ch == '\n')
            {
                if (currentLineWidth > maxLineWidth)
                    maxLineWidth = currentLineWidth;
                currentLineWidth = 0f;
                charsOnLine = 0;
                lineCount++;
                continue;
            }

            float advance = EstimateGlyphWidth(ch, fontSize) * weightScale;
            float spacing = charsOnLine > 0 ? style.LetterSpacing : 0f;

            if (canWrap && charsOnLine > 0 && currentLineWidth + spacing + advance > maxWidth)
            {
                if (currentLineWidth > maxLineWidth)
                    maxLineWidth = currentLineWidth;
                currentLineWidth = advance;
                charsOnLine = 1;
                lineCount++;
            }
            else
            {
                currentLineWidth += spacing + advance;
                charsOnLine++;
            }
        }

        if (currentLineWidth > maxLineWidth)
            maxLineWidth = currentLineWidth;

        float finalWidth = !float.IsInfinity(maxWidth) && !float.IsNaN(maxWidth) && maxWidth > 0f
            ? Math.Min(maxLineWidth, maxWidth)
            : maxLineWidth;

        return new MacSize(finalWidth, lineCount * lineHeight);
    }

    public void DrawText(string text, MacRect bounds, MacTextStyle style)
    {
        _records.Add(new DrawRecord(nameof(DrawText), bounds, FormatTextDetail(text, style), style?.Color));
    }

    private static string? FormatTextDetail(string? text, MacTextStyle? style)
    {
        if (style is null)
            return text;

        bool hasSlant = style.Slant != MacFontSlant.Upright;
        bool hasDecorations = style.Decorations != MacTextDecorations.None;
        bool hasFlowDirection = style.FlowDirection != MacFlowDirection.Auto;
        string? trimmedFeatures = style.OpenTypeFeatures is { Length: > 0 } rawFeatures
            ? rawFeatures.Trim()
            : null;
        bool hasOpenTypeFeatures = trimmedFeatures is { Length: > 0 };

        if (!hasSlant && !hasDecorations && !hasFlowDirection && !hasOpenTypeFeatures)
            return text;

        var sb = new StringBuilder();
        if (!string.IsNullOrEmpty(text))
        {
            sb.Append(text);
            sb.Append(' ');
        }

        sb.Append('[');
        bool first = true;

        if (hasSlant)
        {
            sb.Append("slant=").Append(style.Slant.ToString());
            first = false;
        }

        if (hasDecorations)
        {
            if (!first)
                sb.Append("; ");
            sb.Append("decorations=").Append(style.Decorations.ToString());
            first = false;

            if (style.DecorationColor is MacColor decorationColor)
                sb.Append("; decorationColor=").Append(decorationColor.ToHex());
        }

        if (hasFlowDirection)
        {
            if (!first)
                sb.Append("; ");
            sb.Append("flowDirection=").Append(style.FlowDirection.ToString());
            first = false;
        }

        if (hasOpenTypeFeatures)
        {
            if (!first)
                sb.Append("; ");
            sb.Append("openTypeFeatures=").Append(trimmedFeatures);
        }

        sb.Append(']');
        return sb.ToString();
    }

    private static float ClampOpacity(float opacity) =>
        float.IsNaN(opacity) || float.IsInfinity(opacity)
            ? 1f
            : Math.Max(0f, Math.Min(1f, opacity));

    private static string DescribeBrushKind(MacBrush brush) => brush switch
    {
        MacSolidBrush => "Solid",
        MacLinearGradientBrush => "LinearGradient",
        MacRadialGradientBrush => "RadialGradient",
        _ => "Custom"
    };

    private static string FormatStyledPathDetail(
        int commandCount,
        MacPathFillRule fillRule,
        MacBrush? fill,
        MacStrokeStyle? strokeStyle)
    {
        var sb = new StringBuilder(64);
        sb.Append("commands=").Append(commandCount.ToString(CultureInfo.InvariantCulture));
        sb.Append(",fillRule=").Append(fillRule.ToString());

        if (fill is not null)
            sb.Append(",fill=").Append(DescribeBrushKind(fill));

        if (strokeStyle is not null)
        {
            sb.Append(",w=").Append(strokeStyle.Width.ToString("0.##", CultureInfo.InvariantCulture));
            sb.Append(",cap=").Append(strokeStyle.Cap.ToString());
            sb.Append(",join=").Append(strokeStyle.Join.ToString());
            sb.Append(",miter=").Append(strokeStyle.MiterLimit.ToString("0.##", CultureInfo.InvariantCulture));

            if (strokeStyle.DashPattern is { Length: > 0 } dashes)
            {
                sb.Append(",dashes=").Append(dashes.Length.ToString(CultureInfo.InvariantCulture));
                sb.Append(",dashPhase=").Append(strokeStyle.DashPhase.ToString("0.##", CultureInfo.InvariantCulture));
            }

            if (strokeStyle.Brush is not null)
                sb.Append(",strokeBrush=").Append(DescribeBrushKind(strokeStyle.Brush));
        }

        return sb.ToString();
    }

    private static MacColor? ExtractPrimaryColor(MacBrush? fill, MacColor? stroke) =>
        ExtractBrushColor(fill) ?? stroke;

    private static MacColor? ExtractPrimaryColor(MacBrush? fill, MacBrush? strokeBrush) =>
        ExtractBrushColor(fill) ?? ExtractBrushColor(strokeBrush);

    private static MacColor? ExtractBrushColor(MacBrush? brush)
    {
        if (brush is MacSolidBrush solid)
            return solid.Color;

        if (brush is MacLinearGradientBrush linear && linear.Stops is { Count: > 0 })
            return linear.Stops[0].Color;

        if (brush is MacRadialGradientBrush radial && radial.Stops is { Count: > 0 })
            return radial.Stops[0].Color;

        return null;
    }

    private static MacRect ComputePathBounds(MacVectorPath? path)
    {
        if (path is null || path.Commands.Count == 0)
            return MacRect.Empty;

        bool hasPoint = false;
        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;

        void Include(float x, float y)
        {
            if (!hasPoint)
            {
                minX = maxX = x;
                minY = maxY = y;
                hasPoint = true;
                return;
            }

            if (x < minX) minX = x;
            if (y < minY) minY = y;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
        }

        for (int i = 0; i < path.Commands.Count; i++)
        {
            MacPathCommand cmd = path.Commands[i];
            switch (cmd.Verb)
            {
                case MacPathVerb.MoveTo:
                case MacPathVerb.LineTo:
                    Include(cmd.X1, cmd.Y1);
                    break;
                case MacPathVerb.QuadTo:
                    Include(cmd.X1, cmd.Y1);
                    Include(cmd.X2, cmd.Y2);
                    break;
                case MacPathVerb.CubicTo:
                    Include(cmd.X1, cmd.Y1);
                    Include(cmd.X2, cmd.Y2);
                    Include(cmd.X3, cmd.Y3);
                    break;
            }
        }

        return hasPoint
            ? new MacRect(minX, minY, maxX - minX, maxY - minY)
            : MacRect.Empty;
    }

    private static float EstimateGlyphWidth(char ch, float fontSize)
    {
        if (ch >= 0x2E80)
            return fontSize * 1.0f;

        if (ch == ' ')
            return fontSize * 0.28f;

        if (ch == 'i' || ch == 'l' || ch == 'I' || ch == 'j' || ch == 't' || ch == 'f' || ch == '.' || ch == ',' || ch == ':' || ch == ';' || ch == '!' || ch == '|')
            return fontSize * 0.34f;

        if (ch == 'W' || ch == 'M' || ch == 'w' || ch == 'm' || ch == '@' || ch == '%')
            return fontSize * 0.82f;

        if (char.IsUpper(ch))
            return fontSize * 0.66f;

        return fontSize * 0.54f;
    }

    public void DrawImage(
        MacImageSource image,
        MacRect destRect,
        MacImageStretch stretch = MacImageStretch.Uniform,
        float opacity = 1f,
        MacCornerRadius? clipRadius = null,
        bool squircle = true)
    {
        if (image == null)
            return;

        _records.Add(new DrawRecord(
            nameof(DrawImage),
            destRect,
            string.Format(
                CultureInfo.InvariantCulture,
                "src={0},stretch={1},opacity={2:0.##},squircle={3}",
                image.SourceName ?? image.CacheId.ToString("N"),
                stretch,
                opacity,
                squircle)));
    }
}

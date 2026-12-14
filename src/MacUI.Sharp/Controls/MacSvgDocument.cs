using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Full multi-layer color W3C SVG XML document parser and renderer built on <c>System.Xml.Linq</c>.
/// Supports <c>&lt;svg viewBox&gt;</c>, <c>&lt;g&gt;</c>, <c>&lt;defs&gt;</c>, <c>&lt;linearGradient&gt;</c>,
/// <c>&lt;radialGradient&gt;</c>, <c>&lt;clipPath&gt;</c> (arbitrary multi-shape geometry and <c>clip-rule</c>),
/// <c>&lt;path&gt;</c>, <c>&lt;rect&gt;</c>, <c>&lt;circle&gt;</c>, <c>&lt;ellipse&gt;</c>, <c>&lt;line&gt;</c>,
/// <c>&lt;polyline&gt;</c>, <c>&lt;polygon&gt;</c>, <c>fill-rule</c> (<c>nonzero</c>/<c>evenodd</c>),
/// full <see cref="MacStrokeStyle"/> (dashes, caps, joins, miter limit, and gradient strokes),
/// full 2D affine transforms (<c>translate</c>/<c>scale</c>/<c>rotate</c>/<c>matrix</c>/<c>skewX</c>/<c>skewY</c>),
/// and <c>mix-blend-mode</c> compositing layers via <see cref="IMacVectorCanvas"/> with graceful fallback to <see cref="IMacCanvas"/>.
/// </summary>
public sealed class MacSvgDocument
{
    private const float CircleBezierKappa = 0.5522847498f;

    private readonly List<SvgRenderNode> _rootNodes;
    private readonly Dictionary<string, SvgGradientDef> _gradients;
    private readonly Dictionary<string, SvgClipPathDef> _clipPaths;
    private readonly SvgStyleState _rootStyle;
    private readonly MacBlendMode _rootBlendMode;

    private MacSvgDocument(
        MacRect viewBox,
        float width,
        float height,
        List<SvgRenderNode> rootNodes,
        Dictionary<string, SvgGradientDef> gradients,
        Dictionary<string, SvgClipPathDef> clipPaths,
        SvgStyleState rootStyle,
        MacBlendMode rootBlendMode,
        int elementCount)
    {
        ViewBox = viewBox;
        Width = width;
        Height = height;
        _rootNodes = rootNodes;
        _gradients = gradients;
        _clipPaths = clipPaths;
        _rootStyle = rootStyle;
        _rootBlendMode = rootBlendMode;
        ElementCount = elementCount;
    }

    /// <summary>
    /// Parsed SVG coordinate space (<c>viewBox</c>), defaulting to <c>(0, 0, Width, Height)</c>.
    /// </summary>
    public MacRect ViewBox { get; }

    /// <summary>
    /// Intrinsic SVG width in user units.
    /// </summary>
    public float Width { get; }

    /// <summary>
    /// Intrinsic SVG height in user units.
    /// </summary>
    public float Height { get; }

    /// <summary>
    /// Total number of drawable vector primitives parsed across all layers.
    /// </summary>
    public int ElementCount { get; }

    /// <summary>
    /// Total number of <c>&lt;linearGradient&gt;</c> and <c>&lt;radialGradient&gt;</c> definitions parsed.
    /// </summary>
    public int GradientCount => _gradients.Count;

    /// <summary>
    /// Parses a W3C SVG XML string into an immutable renderable <see cref="MacSvgDocument"/>.
    /// </summary>
    public static MacSvgDocument Parse(string svgXml)
    {
        if (string.IsNullOrWhiteSpace(svgXml))
            throw new ArgumentException("SVG XML content cannot be null or empty.", nameof(svgXml));

        var readerSettings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        };

        XDocument xml;
        using (var stringReader = new StringReader(svgXml))
        using (XmlReader xmlReader = XmlReader.Create(stringReader, readerSettings))
        {
            xml = XDocument.Load(xmlReader, LoadOptions.None);
        }
        XElement? root = xml.Root;
        if (root == null || !string.Equals(root.Name.LocalName, "svg", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("SVG XML must contain a root <svg> element.");

        float attrW = ParseLengthAttribute(root, "width", 0f);
        float attrH = ParseLengthAttribute(root, "height", 0f);
        MacRect viewBox = ParseViewBox(root, attrW, attrH);

        float width = attrW > 0f ? attrW : (viewBox.Width > 0f ? viewBox.Width : 24f);
        float height = attrH > 0f ? attrH : (viewBox.Height > 0f ? viewBox.Height : 24f);
        if (viewBox.IsEmpty)
            viewBox = new MacRect(0f, 0f, width, height);

        var gradients = new Dictionary<string, SvgGradientDef>(StringComparer.Ordinal);
        var clipPaths = new Dictionary<string, SvgClipPathDef>(StringComparer.Ordinal);

        CollectDefinitions(root, gradients, clipPaths);
        ResolveGradientReferences(gradients);

        // SVG default root fill is black unless overridden on <svg> (e.g. fill="none")
        SvgStyleState defaultStyle = new SvgStyleState
        {
            Fill = SvgPaint.FromColor(MacColor.Black),
            Stroke = SvgPaint.None,
            StrokeWidth = 1f,
            Opacity = 1f,
            FillOpacity = 1f,
            StrokeOpacity = 1f,
            FillRule = MacPathFillRule.NonZero,
            StrokeCap = MacStrokeCap.Butt,
            StrokeJoin = MacStrokeJoin.Miter,
            StrokeMiterLimit = 4f,
            StrokeDashArray = null,
            StrokeDashOffset = 0f,
            RoundCap = true,
            HasExplicitStrokeStyle = false
        };

        Dictionary<string, string>? rootInlineStyle = ParseInlineStyle(GetAttributeValue(root, "style"));
        SvgStyleState rootStyle = ParseStyleState(root, defaultStyle, rootInlineStyle, out float rootLocalOpacity);
        rootStyle.Opacity = rootLocalOpacity;
        MacBlendMode rootBlendMode = ParseBlendMode(GetAttrOrStyle(root, rootInlineStyle, "mix-blend-mode"));

        int elementCount = 0;
        List<SvgRenderNode> rootNodes = ParseChildNodes(root, rootStyle, ref elementCount);

        return new MacSvgDocument(viewBox, width, height, rootNodes, gradients, clipPaths, rootStyle, rootBlendMode, elementCount);
    }

    /// <summary>
    /// Attempts to parse an SVG XML string without throwing on malformed input.
    /// </summary>
    public static bool TryParse(string? svgXml, out MacSvgDocument? document)
    {
        document = null;
        if (string.IsNullOrWhiteSpace(svgXml))
            return false;

        try
        {
            document = Parse(svgXml!);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Loads and parses an SVG file from disk.
    /// </summary>
    public static MacSvgDocument FromFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("SVG file path cannot be null or empty.", nameof(path));

        string xml = File.ReadAllText(path);
        return Parse(xml);
    }

    /// <summary>
    /// Renders all parsed vector layers, gradients, clip paths, and transforms into <paramref name="destRect"/>
    /// with aspect-ratio-preserving uniform scaling.
    /// </summary>
    public void Render(IMacCanvas canvas, MacRect destRect, float opacity = 1f, MacColor? currentColor = null)
    {
        if (canvas == null || destRect.IsEmpty || _rootNodes.Count == 0)
            return;

        float clampedOpacity = MathHelper.Clamp(opacity, 0f, 1f);
        if (clampedOpacity <= 0.001f)
            return;

        float rootOpacity = MathHelper.Clamp(clampedOpacity * _rootStyle.Opacity, 0f, 1f);
        if (rootOpacity <= 0.001f)
            return;

        float vbW = Math.Max(0.001f, ViewBox.Width);
        float vbH = Math.Max(0.001f, ViewBox.Height);
        float scale = Math.Min(destRect.Width / vbW, destRect.Height / vbH);
        float drawW = vbW * scale;
        float drawH = vbH * scale;
        float ox = destRect.X + (destRect.Width - drawW) * 0.5f;
        float oy = destRect.Y + (destRect.Height - drawH) * 0.5f;

        MacColor resolvedCurrentColor = currentColor ?? MacColor.Black;

        canvas.Save();
        bool pushedRootLayer = false;
        try
        {
            canvas.Translate(ox, oy);
            canvas.Scale(scale, scale);
            if (Math.Abs(ViewBox.X) > 0.0001f || Math.Abs(ViewBox.Y) > 0.0001f)
                canvas.Translate(-ViewBox.X, -ViewBox.Y);

            if (_rootBlendMode != MacBlendMode.SrcOver && canvas is IMacVectorCanvas vectorCanvas)
            {
                vectorCanvas.SaveLayer(rootOpacity, _rootBlendMode);
                pushedRootLayer = true;
                rootOpacity = 1f;
            }

            RenderNodeList(canvas, _rootNodes, rootOpacity, resolvedCurrentColor);
        }
        finally
        {
            if (pushedRootLayer)
                canvas.Restore();
            canvas.Restore();
        }
    }

    private void RenderNodeList(IMacCanvas canvas, List<SvgRenderNode> nodes, float parentOpacity, MacColor currentColor)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            RenderNode(canvas, nodes[i], parentOpacity, currentColor);
        }
    }

    private void RenderNode(IMacCanvas canvas, SvgRenderNode node, float parentOpacity, MacColor currentColor)
    {
        float effectiveOpacity = MathHelper.Clamp(parentOpacity * node.LocalOpacity, 0f, 1f);
        if (effectiveOpacity <= 0.001f)
            return;

        IMacVectorCanvas? vectorCanvas = canvas as IMacVectorCanvas;

        SvgClipPathDef? clipDef = null;
        if (!string.IsNullOrEmpty(node.ClipPathId))
            _clipPaths.TryGetValue(node.ClipPathId!, out clipDef);

        bool needsState = node.Transforms.Count > 0 || clipDef != null;
        bool useBlendLayer = node.BlendMode != MacBlendMode.SrcOver && vectorCanvas != null;

        bool pushedState = false;
        bool pushedLayer = false;

        try
        {
            if (needsState)
            {
                canvas.Save();
                pushedState = true;

                for (int i = 0; i < node.Transforms.Count; i++)
                {
                    ApplyTransform(canvas, vectorCanvas, node.Transforms[i]);
                }

                if (clipDef != null)
                {
                    ApplyClipPath(canvas, vectorCanvas, clipDef, node.Bounds);
                }
            }

            float drawOpacity = effectiveOpacity;
            if (useBlendLayer)
            {
                vectorCanvas!.SaveLayer(effectiveOpacity, node.BlendMode);
                pushedLayer = true;
                drawOpacity = 1f;
            }

            if (node.Kind == SvgNodeKind.Group)
            {
                RenderNodeList(canvas, node.Children, drawOpacity, currentColor);
                return;
            }

            float fillOpacity = MathHelper.Clamp(drawOpacity * node.Style.FillOpacity, 0f, 1f);
            float strokeOpacity = MathHelper.Clamp(drawOpacity * node.Style.StrokeOpacity, 0f, 1f);

            MacRect shapeBounds = node.Bounds;
            MacBrush? fill = ResolveBrush(node.Style.Fill, shapeBounds, fillOpacity, currentColor);
            float strokeW = Math.Max(0f, node.Style.StrokeWidth);
            bool hasStroke = strokeW > 0.0001f && strokeOpacity > 0.001f && node.Style.Stroke.Kind != SvgPaintKind.None;

            if (hasStroke && vectorCanvas != null && node.Style.NeedsVectorStroke)
            {
                MacBrush? strokeBrush = ResolveBrush(node.Style.Stroke, shapeBounds, strokeOpacity, currentColor);
                MacStrokeStyle? strokeStyle = strokeBrush != null
                    ? new MacStrokeStyle(
                        Width: strokeW,
                        Cap: node.Style.StrokeCap,
                        Join: node.Style.StrokeJoin,
                        MiterLimit: node.Style.StrokeMiterLimit,
                        DashPattern: node.Style.StrokeDashArray,
                        DashPhase: node.Style.StrokeDashOffset,
                        Brush: strokeBrush)
                    : null;

                MacBrush? effectiveFill = node.Kind == SvgNodeKind.Line ? null : fill;
                if (effectiveFill == null && strokeStyle == null)
                    return;

                MacVectorPath? vectorPath = node.Path;
                if (vectorPath != null && vectorPath.Commands.Count > 0)
                {
                    vectorCanvas.DrawPath(vectorPath, effectiveFill, strokeStyle);
                    return;
                }
            }

            MacColor? stroke = hasStroke
                ? ResolveStrokeColor(node.Style.Stroke, strokeOpacity, currentColor)
                : null;

            switch (node.Kind)
            {
                case SvgNodeKind.Rect:
                    if (fill == null && !stroke.HasValue)
                        return;

                    if (node.Rx > 0.001f || node.Ry > 0.001f)
                    {
                        float r = node.Rx > 0.001f && node.Ry > 0.001f
                            ? (node.Rx + node.Ry) * 0.5f
                            : Math.Max(node.Rx, node.Ry);
                        canvas.DrawRoundRect(
                            node.Bounds,
                            new MacCornerRadius(r),
                            fill,
                            stroke,
                            strokeW,
                            squircle: false);
                    }
                    else
                    {
                        canvas.DrawRect(node.Bounds, fill, stroke, strokeW);
                    }
                    break;

                case SvgNodeKind.Ellipse:
                    if (fill == null && !stroke.HasValue)
                        return;
                    canvas.DrawEllipse(node.Bounds, fill, stroke, strokeW);
                    break;

                case SvgNodeKind.Line:
                    if (stroke.HasValue)
                    {
                        canvas.DrawLine(
                            new MacPoint(node.X1, node.Y1),
                            new MacPoint(node.X2, node.Y2),
                            stroke.Value,
                            strokeW,
                            node.Style.RoundCap);
                    }
                    break;

                case SvgNodeKind.Path:
                    if (node.Path != null && node.Path.Commands.Count > 0 && (fill != null || stroke.HasValue))
                    {
                        canvas.DrawPath(node.Path, fill, stroke, strokeW, node.Style.RoundCap);
                    }
                    break;
            }
        }
        finally
        {
            if (pushedLayer)
                canvas.Restore();
            if (pushedState)
                canvas.Restore();
        }
    }

    private static void ApplyTransform(IMacCanvas canvas, IMacVectorCanvas? vectorCanvas, SvgTransformOp op)
    {
        switch (op.Kind)
        {
            case SvgTransformKind.Translate:
                canvas.Translate(op.A, op.B);
                break;

            case SvgTransformKind.Scale:
                canvas.Scale(op.A, op.B);
                break;

            case SvgTransformKind.Rotate:
                canvas.Rotate(op.A, op.B, op.C);
                break;

            case SvgTransformKind.Matrix:
            case SvgTransformKind.SkewX:
            case SvgTransformKind.SkewY:
                if (vectorCanvas != null)
                {
                    vectorCanvas.ConcatMatrix(op.Matrix);
                }
                else if (Math.Abs(op.Matrix.M12) < 0.0001f && Math.Abs(op.Matrix.M21) < 0.0001f)
                {
                    if (Math.Abs(op.Matrix.OffsetX) > 0.0001f || Math.Abs(op.Matrix.OffsetY) > 0.0001f)
                        canvas.Translate(op.Matrix.OffsetX, op.Matrix.OffsetY);
                    if (Math.Abs(op.Matrix.M11 - 1f) > 0.0001f || Math.Abs(op.Matrix.M22 - 1f) > 0.0001f)
                        canvas.Scale(op.Matrix.M11, op.Matrix.M22);
                }
                break;
        }
    }

    private static void ApplyClipPath(
        IMacCanvas canvas,
        IMacVectorCanvas? vectorCanvas,
        SvgClipPathDef clipDef,
        MacRect targetBounds)
    {
        if (vectorCanvas != null && clipDef.Path.Commands.Count > 0)
        {
            if (clipDef.ObjectBoundingBox)
            {
                if (targetBounds.Width <= 0f || targetBounds.Height <= 0f)
                    return;

                var mapped = new MacVectorPath { FillRule = clipDef.Path.FillRule };
                var obbMatrix = new MacMatrix2D(
                    targetBounds.Width,
                    0f,
                    0f,
                    targetBounds.Height,
                    targetBounds.X,
                    targetBounds.Y);
                AppendPathCommands(mapped, clipDef.Path, obbMatrix);
                vectorCanvas.ClipPath(mapped);
            }
            else
            {
                vectorCanvas.ClipPath(clipDef.Path);
            }
            return;
        }

        MacRect rect = clipDef.FallbackRect;
        float cornerRadius = clipDef.FallbackCornerRadius;
        if (clipDef.ObjectBoundingBox)
        {
            if (targetBounds.Width <= 0f || targetBounds.Height <= 0f)
                return;

            rect = new MacRect(
                targetBounds.X + rect.X * targetBounds.Width,
                targetBounds.Y + rect.Y * targetBounds.Height,
                rect.Width * targetBounds.Width,
                rect.Height * targetBounds.Height);
            cornerRadius *= Math.Min(targetBounds.Width, targetBounds.Height);
        }

        if (rect.IsEmpty)
            return;

        if (cornerRadius > 0.001f)
            canvas.ClipRoundRect(rect, new MacCornerRadius(cornerRadius), squircle: false);
        else
            canvas.ClipRect(rect);
    }

    private MacBrush? ResolveBrush(SvgPaint paint, MacRect shapeBounds, float opacity, MacColor currentColor)
    {
        if (opacity <= 0.001f || paint.Kind == SvgPaintKind.None)
            return null;

        if (paint.Kind == SvgPaintKind.CurrentColor)
            return new MacSolidBrush(currentColor.MultiplyOpacity(opacity));

        if (paint.Kind == SvgPaintKind.Color)
            return new MacSolidBrush(paint.Color.MultiplyOpacity(opacity));

        if (paint.Kind == SvgPaintKind.Url &&
            !string.IsNullOrEmpty(paint.ReferenceId) &&
            _gradients.TryGetValue(paint.ReferenceId!, out SvgGradientDef? grad) &&
            grad.Stops.Count > 0)
        {
            var stops = new MacGradientStop[grad.Stops.Count];
            for (int i = 0; i < grad.Stops.Count; i++)
            {
                MacGradientStop stop = grad.Stops[i];
                stops[i] = new MacGradientStop(stop.Offset, stop.Color.MultiplyOpacity(opacity));
            }

            if (grad.IsRadial)
            {
                float cx = grad.Cx;
                float cy = grad.Cy;
                float r = grad.R;

                if (grad.UserSpaceOnUse)
                {
                    cx = shapeBounds.Width > 0.0001f ? (grad.Cx - shapeBounds.X) / shapeBounds.Width : 0.5f;
                    cy = shapeBounds.Height > 0.0001f ? (grad.Cy - shapeBounds.Y) / shapeBounds.Height : 0.5f;
                    float denom = Math.Max(0.0001f, Math.Max(shapeBounds.Width, shapeBounds.Height));
                    r = grad.R / denom;
                }

                return new MacRadialGradientBrush(new MacPoint(cx, cy), Math.Max(0.001f, r), stops);
            }
            else
            {
                float x1 = grad.X1;
                float y1 = grad.Y1;
                float x2 = grad.X2;
                float y2 = grad.Y2;

                if (grad.UserSpaceOnUse)
                {
                    x1 = shapeBounds.Width > 0.0001f ? (grad.X1 - shapeBounds.X) / shapeBounds.Width : 0f;
                    y1 = shapeBounds.Height > 0.0001f ? (grad.Y1 - shapeBounds.Y) / shapeBounds.Height : 0f;
                    x2 = shapeBounds.Width > 0.0001f ? (grad.X2 - shapeBounds.X) / shapeBounds.Width : 1f;
                    y2 = shapeBounds.Height > 0.0001f ? (grad.Y2 - shapeBounds.Y) / shapeBounds.Height : 0f;
                }

                return new MacLinearGradientBrush(new MacPoint(x1, y1), new MacPoint(x2, y2), stops);
            }
        }

        return null;
    }

    private MacColor? ResolveStrokeColor(SvgPaint paint, float opacity, MacColor currentColor)
    {
        if (opacity <= 0.001f || paint.Kind == SvgPaintKind.None)
            return null;

        if (paint.Kind == SvgPaintKind.CurrentColor)
            return currentColor.MultiplyOpacity(opacity);

        if (paint.Kind == SvgPaintKind.Color)
            return paint.Color.MultiplyOpacity(opacity);

        if (paint.Kind == SvgPaintKind.Url &&
            !string.IsNullOrEmpty(paint.ReferenceId) &&
            _gradients.TryGetValue(paint.ReferenceId!, out SvgGradientDef? grad) &&
            grad.Stops.Count > 0)
        {
            // IMacCanvas stroke accepts a solid MacColor; pick a balanced average across gradient stops
            double rSum = 0d;
            double gSum = 0d;
            double bSum = 0d;
            double aSum = 0d;
            for (int i = 0; i < grad.Stops.Count; i++)
            {
                MacColor c = grad.Stops[i].Color;
                rSum += c.R;
                gSum += c.G;
                bSum += c.B;
                aSum += c.A;
            }

            double count = grad.Stops.Count;
            MacColor avg = new(
                (byte)Math.Round(aSum / count),
                (byte)Math.Round(rSum / count),
                (byte)Math.Round(gSum / count),
                (byte)Math.Round(bSum / count));
            return avg.MultiplyOpacity(opacity);
        }

        return null;
    }

    // -------------------------------------------------------------------------
    // XML Parsing Helpers
    // -------------------------------------------------------------------------

    private static void CollectDefinitions(
        XElement parent,
        Dictionary<string, SvgGradientDef> gradients,
        Dictionary<string, SvgClipPathDef> clipPaths)
    {
        foreach (XElement el in parent.Descendants())
        {
            string tag = el.Name.LocalName;
            if (string.Equals(tag, "linearGradient", StringComparison.OrdinalIgnoreCase))
            {
                SvgGradientDef? def = ParseLinearGradient(el);
                if (def != null && !string.IsNullOrEmpty(def.Id))
                    gradients[def.Id] = def;
            }
            else if (string.Equals(tag, "radialGradient", StringComparison.OrdinalIgnoreCase))
            {
                SvgGradientDef? def = ParseRadialGradient(el);
                if (def != null && !string.IsNullOrEmpty(def.Id))
                    gradients[def.Id] = def;
            }
            else if (string.Equals(tag, "clipPath", StringComparison.OrdinalIgnoreCase))
            {
                SvgClipPathDef? clip = ParseClipPath(el);
                if (clip != null && !string.IsNullOrEmpty(clip.Id))
                    clipPaths[clip.Id] = clip;
            }
        }
    }

    private static SvgGradientDef? ParseLinearGradient(XElement el)
    {
        string? id = GetAttributeValue(el, "id");
        if (string.IsNullOrWhiteSpace(id))
            return null;

        string? units = GetAttributeValue(el, "gradientUnits");
        bool userSpace = string.Equals(units, "userSpaceOnUse", StringComparison.OrdinalIgnoreCase);

        float x1 = ParseGradientCoord(GetAttributeValue(el, "x1"), userSpace, defaultValue: 0f);
        float y1 = ParseGradientCoord(GetAttributeValue(el, "y1"), userSpace, defaultValue: 0f);
        float x2 = ParseGradientCoord(GetAttributeValue(el, "x2"), userSpace, defaultValue: userSpace ? 100f : 1f);
        float y2 = ParseGradientCoord(GetAttributeValue(el, "y2"), userSpace, defaultValue: 0f);

        List<MacGradientStop> stops = ParseGradientStops(el);
        string? href = GetHrefReferenceId(el);

        return new SvgGradientDef(
            id: id!.Trim(),
            isRadial: false,
            userSpaceOnUse: userSpace,
            x1: x1,
            y1: y1,
            x2: x2,
            y2: y2,
            cx: 0.5f,
            cy: 0.5f,
            r: 0.5f,
            stops: stops,
            hrefId: href);
    }

    private static SvgGradientDef? ParseRadialGradient(XElement el)
    {
        string? id = GetAttributeValue(el, "id");
        if (string.IsNullOrWhiteSpace(id))
            return null;

        string? units = GetAttributeValue(el, "gradientUnits");
        bool userSpace = string.Equals(units, "userSpaceOnUse", StringComparison.OrdinalIgnoreCase);

        float cx = ParseGradientCoord(GetAttributeValue(el, "cx"), userSpace, defaultValue: 0.5f);
        float cy = ParseGradientCoord(GetAttributeValue(el, "cy"), userSpace, defaultValue: 0.5f);
        float r = ParseGradientCoord(GetAttributeValue(el, "r"), userSpace, defaultValue: 0.5f);

        List<MacGradientStop> stops = ParseGradientStops(el);
        string? href = GetHrefReferenceId(el);

        return new SvgGradientDef(
            id: id!.Trim(),
            isRadial: true,
            userSpaceOnUse: userSpace,
            x1: 0f,
            y1: 0f,
            x2: 1f,
            y2: 0f,
            cx: cx,
            cy: cy,
            r: r,
            stops: stops,
            hrefId: href);
    }

    private static List<MacGradientStop> ParseGradientStops(XElement gradientEl)
    {
        var stops = new List<MacGradientStop>();
        foreach (XElement child in gradientEl.Elements())
        {
            if (!string.Equals(child.Name.LocalName, "stop", StringComparison.OrdinalIgnoreCase))
                continue;

            Dictionary<string, string>? inlineStyle = ParseInlineStyle(GetAttributeValue(child, "style"));

            string? offsetRaw = GetAttrOrStyle(child, inlineStyle, "offset");
            float offset = ParseOffset(offsetRaw);

            string? colorRaw = GetAttrOrStyle(child, inlineStyle, "stop-color");
            MacColor color = TryParseColor(colorRaw, out MacColor parsedColor) ? parsedColor : MacColor.Black;

            string? opacityRaw = GetAttrOrStyle(child, inlineStyle, "stop-opacity");
            if (TryParseFloat(opacityRaw, out float stopOpacity))
                color = color.MultiplyOpacity(MathHelper.Clamp(stopOpacity, 0f, 1f));

            stops.Add(new MacGradientStop(offset, color));
        }

        return stops;
    }

    private static void ResolveGradientReferences(Dictionary<string, SvgGradientDef> gradients)
    {
        foreach (KeyValuePair<string, SvgGradientDef> pair in gradients)
        {
            SvgGradientDef def = pair.Value;
            if (def.Stops.Count == 0 && !string.IsNullOrEmpty(def.HrefId))
            {
                string? targetId = def.HrefId;
                int depth = 0;
                while (!string.IsNullOrEmpty(targetId) && depth++ < 8 && gradients.TryGetValue(targetId!, out SvgGradientDef? target))
                {
                    if (target.Stops.Count > 0)
                    {
                        def.Stops.AddRange(target.Stops);
                        break;
                    }
                    targetId = target.HrefId;
                }
            }
        }
    }

    private static SvgClipPathDef? ParseClipPath(XElement el)
    {
        string? id = GetAttributeValue(el, "id");
        if (string.IsNullOrWhiteSpace(id))
            return null;

        Dictionary<string, string>? clipInlineStyle = ParseInlineStyle(GetAttributeValue(el, "style"));
        MacPathFillRule rootClipRule = MacPathFillRule.NonZero;
        if (TryParseFillRule(GetAttrOrStyle(el, clipInlineStyle, "clip-rule"), out MacPathFillRule parsedRule))
            rootClipRule = parsedRule;

        bool objectBoundingBox = string.Equals(
            GetAttributeValue(el, "clipPathUnits")?.Trim(),
            "objectBoundingBox",
            StringComparison.OrdinalIgnoreCase);

        MacMatrix2D? clipMatrix = ComposeTransformMatrix(
            ParseTransforms(GetAttrOrStyle(el, clipInlineStyle, "transform")));

        var combinedPath = new MacVectorPath();
        int shapeCount = 0;
        bool anyEvenOdd = false;
        MacRect singleFallbackRect = MacRect.Empty;
        float singleFallbackRadius = 0f;

        AppendClipPathChildren(
            el,
            rootClipRule,
            clipMatrix,
            combinedPath,
            ref shapeCount,
            ref anyEvenOdd,
            ref singleFallbackRect,
            ref singleFallbackRadius);

        if (combinedPath.Commands.Count == 0)
            return null;

        combinedPath.FillRule = anyEvenOdd ? MacPathFillRule.EvenOdd : MacPathFillRule.NonZero;

        MacRect fallbackRect = shapeCount == 1 && !singleFallbackRect.IsEmpty
            ? singleFallbackRect
            : ComputePathBounds(combinedPath);
        float fallbackRadius = shapeCount == 1 && !singleFallbackRect.IsEmpty
            ? singleFallbackRadius
            : 0f;

        return new SvgClipPathDef(id!.Trim(), combinedPath, fallbackRect, fallbackRadius, objectBoundingBox);
    }

    private static void AppendClipPathChildren(
        XElement container,
        MacPathFillRule inheritedClipRule,
        MacMatrix2D? inheritedMatrix,
        MacVectorPath combinedPath,
        ref int shapeCount,
        ref bool anyEvenOdd,
        ref MacRect singleFallbackRect,
        ref float singleFallbackRadius)
    {
        foreach (XElement child in container.Elements())
        {
            string tag = child.Name.LocalName;
            Dictionary<string, string>? childStyle = ParseInlineStyle(GetAttributeValue(child, "style"));

            string? display = GetAttrOrStyle(child, childStyle, "display");
            if (string.Equals(display, "none", StringComparison.OrdinalIgnoreCase))
                continue;

            string? visibility = GetAttrOrStyle(child, childStyle, "visibility");
            if (string.Equals(visibility, "hidden", StringComparison.OrdinalIgnoreCase))
                continue;

            MacPathFillRule childRule = inheritedClipRule;
            if (TryParseFillRule(GetAttrOrStyle(child, childStyle, "clip-rule"), out MacPathFillRule explicitRule))
                childRule = explicitRule;

            MacMatrix2D? childMatrix = ComposeTransformMatrix(
                ParseTransforms(GetAttrOrStyle(child, childStyle, "transform")));
            MacMatrix2D? effectiveMatrix = CombineMatrices(inheritedMatrix, childMatrix);

            if (string.Equals(tag, "g", StringComparison.OrdinalIgnoreCase))
            {
                AppendClipPathChildren(
                    child,
                    childRule,
                    effectiveMatrix,
                    combinedPath,
                    ref shapeCount,
                    ref anyEvenOdd,
                    ref singleFallbackRect,
                    ref singleFallbackRadius);
                continue;
            }

            MacVectorPath? shapePath = null;
            MacRect candidateFallbackRect = MacRect.Empty;
            float candidateFallbackRadius = 0f;

            if (string.Equals(tag, "path", StringComparison.OrdinalIgnoreCase))
            {
                MacVectorPath parsed = MacSvgPathParser.Parse(GetAttributeValue(child, "d"));
                if (parsed.Commands.Count > 0)
                    shapePath = parsed;
            }
            else if (string.Equals(tag, "rect", StringComparison.OrdinalIgnoreCase))
            {
                float x = ParseLengthAttribute(child, "x", 0f);
                float y = ParseLengthAttribute(child, "y", 0f);
                float w = ParseLengthAttribute(child, "width", 0f);
                float h = ParseLengthAttribute(child, "height", 0f);
                if (w > 0f && h > 0f)
                {
                    string? rxAttr = GetAttributeValue(child, "rx");
                    string? ryAttr = GetAttributeValue(child, "ry");
                    bool hasRx = TryParseLength(rxAttr, out float rx);
                    bool hasRy = TryParseLength(ryAttr, out float ry);
                    if (hasRx && !hasRy) ry = rx;
                    else if (!hasRx && hasRy) rx = ry;

                    rx = MathHelper.Clamp(rx, 0f, w * 0.5f);
                    ry = MathHelper.Clamp(ry, 0f, h * 0.5f);

                    shapePath = CreateRectPath(x, y, w, h, rx, ry);
                    if (!effectiveMatrix.HasValue || effectiveMatrix.Value.IsIdentity)
                    {
                        candidateFallbackRect = new MacRect(x, y, w, h);
                        candidateFallbackRadius = rx > 0f && ry > 0f ? (rx + ry) * 0.5f : Math.Max(rx, ry);
                    }
                }
            }
            else if (string.Equals(tag, "circle", StringComparison.OrdinalIgnoreCase))
            {
                float cx = ParseLengthAttribute(child, "cx", 0f);
                float cy = ParseLengthAttribute(child, "cy", 0f);
                float r = ParseLengthAttribute(child, "r", 0f);
                if (r > 0f)
                {
                    shapePath = CreateEllipsePath(cx, cy, r, r);
                    if (!effectiveMatrix.HasValue || effectiveMatrix.Value.IsIdentity)
                    {
                        candidateFallbackRect = new MacRect(cx - r, cy - r, r * 2f, r * 2f);
                        candidateFallbackRadius = r;
                    }
                }
            }
            else if (string.Equals(tag, "ellipse", StringComparison.OrdinalIgnoreCase))
            {
                float cx = ParseLengthAttribute(child, "cx", 0f);
                float cy = ParseLengthAttribute(child, "cy", 0f);
                float rx = ParseLengthAttribute(child, "rx", 0f);
                float ry = ParseLengthAttribute(child, "ry", 0f);
                if (rx > 0f && ry > 0f)
                {
                    shapePath = CreateEllipsePath(cx, cy, rx, ry);
                    if (!effectiveMatrix.HasValue || effectiveMatrix.Value.IsIdentity)
                    {
                        candidateFallbackRect = new MacRect(cx - rx, cy - ry, rx * 2f, ry * 2f);
                        candidateFallbackRadius = Math.Min(rx, ry);
                    }
                }
            }
            else if (string.Equals(tag, "polygon", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(tag, "polyline", StringComparison.OrdinalIgnoreCase))
            {
                bool close = string.Equals(tag, "polygon", StringComparison.OrdinalIgnoreCase);
                MacVectorPath? polyPath = ParsePointsPath(GetAttributeValue(child, "points"), close);
                if (polyPath != null && polyPath.Commands.Count > 0)
                    shapePath = polyPath;
            }

            if (shapePath != null && shapePath.Commands.Count > 0)
            {
                AppendPathCommands(combinedPath, shapePath, effectiveMatrix);
                shapeCount++;
                if (childRule == MacPathFillRule.EvenOdd)
                    anyEvenOdd = true;

                if (shapeCount == 1)
                {
                    singleFallbackRect = candidateFallbackRect;
                    singleFallbackRadius = candidateFallbackRadius;
                }
                else
                {
                    singleFallbackRect = MacRect.Empty;
                    singleFallbackRadius = 0f;
                }
            }
        }
    }

    private static List<SvgRenderNode> ParseChildNodes(XElement container, SvgStyleState inheritedStyle, ref int elementCount)
    {
        var nodes = new List<SvgRenderNode>();
        foreach (XElement el in container.Elements())
        {
            string tag = el.Name.LocalName;
            if (string.Equals(tag, "defs", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tag, "title", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tag, "desc", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tag, "metadata", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tag, "style", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tag, "linearGradient", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tag, "radialGradient", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tag, "clipPath", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Dictionary<string, string>? inlineStyle = ParseInlineStyle(GetAttributeValue(el, "style"));
            string? display = GetAttrOrStyle(el, inlineStyle, "display");
            if (string.Equals(display, "none", StringComparison.OrdinalIgnoreCase))
                continue;

            string? visibility = GetAttrOrStyle(el, inlineStyle, "visibility");
            if (string.Equals(visibility, "hidden", StringComparison.OrdinalIgnoreCase))
                continue;

            SvgStyleState style = ParseStyleState(el, inheritedStyle, inlineStyle, out float localOpacity);
            List<SvgTransformOp> transforms = ParseTransforms(GetAttrOrStyle(el, inlineStyle, "transform"));
            string? clipPathId = ExtractUrlId(GetAttrOrStyle(el, inlineStyle, "clip-path"));
            MacBlendMode blendMode = ParseBlendMode(GetAttrOrStyle(el, inlineStyle, "mix-blend-mode"));

            if (string.Equals(tag, "g", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tag, "svg", StringComparison.OrdinalIgnoreCase))
            {
                List<SvgRenderNode> children = ParseChildNodes(el, style, ref elementCount);
                if (children.Count > 0)
                {
                    nodes.Add(SvgRenderNode.CreateGroup(children, style, localOpacity, transforms, clipPathId, blendMode));
                }
                continue;
            }

            if (string.Equals(tag, "path", StringComparison.OrdinalIgnoreCase))
            {
                string? d = GetAttributeValue(el, "d");
                MacVectorPath path = MacSvgPathParser.Parse(d);
                if (path.Commands.Count > 0)
                {
                    path.FillRule = style.FillRule;
                    elementCount++;
                    nodes.Add(SvgRenderNode.CreatePath(path, ComputePathBounds(path), style, localOpacity, transforms, clipPathId, blendMode));
                }
                continue;
            }

            if (string.Equals(tag, "rect", StringComparison.OrdinalIgnoreCase))
            {
                float x = ParseLengthAttribute(el, "x", 0f);
                float y = ParseLengthAttribute(el, "y", 0f);
                float w = ParseLengthAttribute(el, "width", 0f);
                float h = ParseLengthAttribute(el, "height", 0f);
                if (w > 0f && h > 0f)
                {
                    string? rxAttr = GetAttributeValue(el, "rx");
                    string? ryAttr = GetAttributeValue(el, "ry");
                    bool hasRx = TryParseLength(rxAttr, out float rx);
                    bool hasRy = TryParseLength(ryAttr, out float ry);
                    if (hasRx && !hasRy) ry = rx;
                    else if (!hasRx && hasRy) rx = ry;

                    rx = MathHelper.Clamp(rx, 0f, w * 0.5f);
                    ry = MathHelper.Clamp(ry, 0f, h * 0.5f);

                    MacVectorPath? vectorPath = style.HasActiveVectorStroke
                        ? CreateRectPath(x, y, w, h, rx, ry, style.FillRule)
                        : null;

                    elementCount++;
                    nodes.Add(SvgRenderNode.CreateRect(
                        new MacRect(x, y, w, h),
                        rx,
                        ry,
                        vectorPath,
                        style,
                        localOpacity,
                        transforms,
                        clipPathId,
                        blendMode));
                }
                continue;
            }

            if (string.Equals(tag, "circle", StringComparison.OrdinalIgnoreCase))
            {
                float cx = ParseLengthAttribute(el, "cx", 0f);
                float cy = ParseLengthAttribute(el, "cy", 0f);
                float r = ParseLengthAttribute(el, "r", 0f);
                if (r > 0f)
                {
                    MacVectorPath? vectorPath = style.HasActiveVectorStroke
                        ? CreateEllipsePath(cx, cy, r, r, style.FillRule)
                        : null;

                    elementCount++;
                    nodes.Add(SvgRenderNode.CreateEllipse(
                        new MacRect(cx - r, cy - r, r * 2f, r * 2f),
                        vectorPath,
                        style,
                        localOpacity,
                        transforms,
                        clipPathId,
                        blendMode));
                }
                continue;
            }

            if (string.Equals(tag, "ellipse", StringComparison.OrdinalIgnoreCase))
            {
                float cx = ParseLengthAttribute(el, "cx", 0f);
                float cy = ParseLengthAttribute(el, "cy", 0f);
                float rx = ParseLengthAttribute(el, "rx", 0f);
                float ry = ParseLengthAttribute(el, "ry", 0f);
                if (rx > 0f && ry > 0f)
                {
                    MacVectorPath? vectorPath = style.HasActiveVectorStroke
                        ? CreateEllipsePath(cx, cy, rx, ry, style.FillRule)
                        : null;

                    elementCount++;
                    nodes.Add(SvgRenderNode.CreateEllipse(
                        new MacRect(cx - rx, cy - ry, rx * 2f, ry * 2f),
                        vectorPath,
                        style,
                        localOpacity,
                        transforms,
                        clipPathId,
                        blendMode));
                }
                continue;
            }

            if (string.Equals(tag, "line", StringComparison.OrdinalIgnoreCase))
            {
                float x1 = ParseLengthAttribute(el, "x1", 0f);
                float y1 = ParseLengthAttribute(el, "y1", 0f);
                float x2 = ParseLengthAttribute(el, "x2", 0f);
                float y2 = ParseLengthAttribute(el, "y2", 0f);
                MacVectorPath? vectorPath = style.HasActiveVectorStroke
                    ? CreateLinePath(x1, y1, x2, y2)
                    : null;

                elementCount++;
                nodes.Add(SvgRenderNode.CreateLine(
                    x1,
                    y1,
                    x2,
                    y2,
                    vectorPath,
                    style,
                    localOpacity,
                    transforms,
                    clipPathId,
                    blendMode));
                continue;
            }

            if (string.Equals(tag, "polyline", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tag, "polygon", StringComparison.OrdinalIgnoreCase))
            {
                bool close = string.Equals(tag, "polygon", StringComparison.OrdinalIgnoreCase);
                MacVectorPath? polyPath = ParsePointsPath(GetAttributeValue(el, "points"), close);
                if (polyPath != null && polyPath.Commands.Count > 0)
                {
                    polyPath.FillRule = style.FillRule;
                    elementCount++;
                    nodes.Add(SvgRenderNode.CreatePath(polyPath, ComputePathBounds(polyPath), style, localOpacity, transforms, clipPathId, blendMode));
                }
            }
        }

        return nodes;
    }

    private static SvgStyleState ParseStyleState(
        XElement el,
        SvgStyleState inherited,
        Dictionary<string, string>? inlineStyle,
        out float localOpacity)
    {
        SvgStyleState state = inherited;
        localOpacity = 1f;

        string? opacityRaw = GetAttrOrStyle(el, inlineStyle, "opacity");
        if (TryParseFloat(opacityRaw, out float op))
            localOpacity = MathHelper.Clamp(op, 0f, 1f);

        string? fillRaw = GetAttrOrStyle(el, inlineStyle, "fill");
        if (!string.IsNullOrWhiteSpace(fillRaw))
            state.Fill = ParsePaint(fillRaw!);

        string? strokeRaw = GetAttrOrStyle(el, inlineStyle, "stroke");
        if (!string.IsNullOrWhiteSpace(strokeRaw))
            state.Stroke = ParsePaint(strokeRaw!);

        string? strokeWidthRaw = GetAttrOrStyle(el, inlineStyle, "stroke-width");
        if (TryParseLength(strokeWidthRaw, out float sw))
            state.StrokeWidth = Math.Max(0f, sw);

        string? fillOpacityRaw = GetAttrOrStyle(el, inlineStyle, "fill-opacity");
        if (TryParseFloat(fillOpacityRaw, out float fo))
            state.FillOpacity = MathHelper.Clamp(fo, 0f, 1f);

        string? strokeOpacityRaw = GetAttrOrStyle(el, inlineStyle, "stroke-opacity");
        if (TryParseFloat(strokeOpacityRaw, out float so))
            state.StrokeOpacity = MathHelper.Clamp(so, 0f, 1f);

        string? fillRuleRaw = GetAttrOrStyle(el, inlineStyle, "fill-rule");
        if (TryParseFillRule(fillRuleRaw, out MacPathFillRule fillRule))
            state.FillRule = fillRule;

        string? lineCapRaw = GetAttrOrStyle(el, inlineStyle, "stroke-linecap");
        if (TryParseStrokeCap(lineCapRaw, out MacStrokeCap strokeCap))
        {
            state.StrokeCap = strokeCap;
            state.RoundCap = strokeCap == MacStrokeCap.Round;
            state.HasExplicitStrokeStyle = true;
        }

        string? lineJoinRaw = GetAttrOrStyle(el, inlineStyle, "stroke-linejoin");
        if (TryParseStrokeJoin(lineJoinRaw, out MacStrokeJoin strokeJoin))
        {
            state.StrokeJoin = strokeJoin;
            state.HasExplicitStrokeStyle = true;
        }

        string? miterLimitRaw = GetAttrOrStyle(el, inlineStyle, "stroke-miterlimit");
        if (TryParseFloat(miterLimitRaw, out float miterLimit) && IsFinite(miterLimit) && miterLimit >= 1f)
        {
            state.StrokeMiterLimit = miterLimit;
            state.HasExplicitStrokeStyle = true;
        }

        string? dashArrayRaw = GetAttrOrStyle(el, inlineStyle, "stroke-dasharray");
        if (TryParseDashArray(dashArrayRaw, out float[]? dashArray))
        {
            state.StrokeDashArray = dashArray;
        }

        string? dashOffsetRaw = GetAttrOrStyle(el, inlineStyle, "stroke-dashoffset");
        if (TryParseLength(dashOffsetRaw, out float dashOffset) && IsFinite(dashOffset))
        {
            state.StrokeDashOffset = dashOffset;
        }

        return state;
    }

    private static bool TryParseFillRule(string? raw, out MacPathFillRule fillRule)
    {
        fillRule = MacPathFillRule.NonZero;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string s = raw!.Trim();
        if (string.Equals(s, "evenodd", StringComparison.OrdinalIgnoreCase))
        {
            fillRule = MacPathFillRule.EvenOdd;
            return true;
        }

        if (string.Equals(s, "nonzero", StringComparison.OrdinalIgnoreCase))
        {
            fillRule = MacPathFillRule.NonZero;
            return true;
        }

        return false;
    }

    private static bool TryParseStrokeCap(string? raw, out MacStrokeCap cap)
    {
        cap = MacStrokeCap.Butt;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string s = raw!.Trim();
        if (string.Equals(s, "butt", StringComparison.OrdinalIgnoreCase))
        {
            cap = MacStrokeCap.Butt;
            return true;
        }

        if (string.Equals(s, "round", StringComparison.OrdinalIgnoreCase))
        {
            cap = MacStrokeCap.Round;
            return true;
        }

        if (string.Equals(s, "square", StringComparison.OrdinalIgnoreCase))
        {
            cap = MacStrokeCap.Square;
            return true;
        }

        return false;
    }

    private static bool TryParseStrokeJoin(string? raw, out MacStrokeJoin join)
    {
        join = MacStrokeJoin.Miter;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string s = raw!.Trim();
        if (string.Equals(s, "miter", StringComparison.OrdinalIgnoreCase))
        {
            join = MacStrokeJoin.Miter;
            return true;
        }

        if (string.Equals(s, "round", StringComparison.OrdinalIgnoreCase))
        {
            join = MacStrokeJoin.Round;
            return true;
        }

        if (string.Equals(s, "bevel", StringComparison.OrdinalIgnoreCase))
        {
            join = MacStrokeJoin.Bevel;
            return true;
        }

        return false;
    }

    private static bool TryParseDashArray(string? raw, out float[]? dashArray)
    {
        dashArray = null;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string s = raw!.Trim();
        if (string.Equals(s, "inherit", StringComparison.OrdinalIgnoreCase))
            return false;

        if (string.Equals(s, "none", StringComparison.OrdinalIgnoreCase))
        {
            dashArray = null;
            return true;
        }

        List<float> values = ParseFloatList(s);
        if (values.Count == 0)
            return false;

        float sum = 0f;
        for (int i = 0; i < values.Count; i++)
        {
            float v = values[i];
            if (!IsFinite(v) || v < 0f)
                return false;
            sum += v;
        }

        if (sum <= 0f)
        {
            dashArray = null;
            return true;
        }

        // Per W3C SVG 1.1 §11.4, an odd-length dasharray is repeated to yield an even count.
        if ((values.Count & 1) == 1)
        {
            int count = values.Count;
            var doubled = new float[count * 2];
            for (int i = 0; i < count; i++)
            {
                doubled[i] = values[i];
                doubled[i + count] = values[i];
            }
            dashArray = doubled;
            return true;
        }

        dashArray = values.ToArray();
        return true;
    }

    private static MacBlendMode ParseBlendMode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return MacBlendMode.SrcOver;

        return raw!.Trim().ToLowerInvariant() switch
        {
            "multiply" => MacBlendMode.Multiply,
            "screen" => MacBlendMode.Screen,
            "overlay" => MacBlendMode.Overlay,
            "darken" => MacBlendMode.Darken,
            "lighten" => MacBlendMode.Lighten,
            "plus" or "plus-lighter" or "lighter" => MacBlendMode.Plus,
            "src-in" or "srcin" => MacBlendMode.SrcIn,
            "dst-in" or "dstin" => MacBlendMode.DstIn,
            "src-out" or "srcout" => MacBlendMode.SrcOut,
            "dst-out" or "dstout" => MacBlendMode.DstOut,
            "clear" => MacBlendMode.Clear,
            _ => MacBlendMode.SrcOver
        };
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private static SvgPaint ParsePaint(string raw)
    {
        string value = raw.Trim();
        if (value.Length == 0 || string.Equals(value, "none", StringComparison.OrdinalIgnoreCase))
            return SvgPaint.None;

        if (string.Equals(value, "currentColor", StringComparison.OrdinalIgnoreCase))
            return SvgPaint.CurrentColor;

        string? urlId = ExtractUrlId(value);
        if (!string.IsNullOrEmpty(urlId))
            return SvgPaint.FromUrl(urlId!);

        if (TryParseColor(value, out MacColor color))
            return SvgPaint.FromColor(color);

        return SvgPaint.None;
    }

    private static string? ExtractUrlId(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        string s = raw!.Trim();
        int urlIdx = s.IndexOf("url(", StringComparison.OrdinalIgnoreCase);
        if (urlIdx < 0)
            return null;

        int open = urlIdx + 4;
        int close = s.IndexOf(')', open);
        if (close <= open)
            return null;

        string inner = s.Substring(open, close - open).Trim().Trim('\'', '"').Trim();
        if (inner.StartsWith("#", StringComparison.Ordinal))
            inner = inner.Substring(1);

        return inner.Length > 0 ? inner : null;
    }

    private static string? GetHrefReferenceId(XElement el)
    {
        foreach (XAttribute attr in el.Attributes())
        {
            if (string.Equals(attr.Name.LocalName, "href", StringComparison.OrdinalIgnoreCase))
            {
                string val = attr.Value.Trim();
                if (val.StartsWith("#", StringComparison.Ordinal))
                    return val.Substring(1);
                return val;
            }
        }

        return null;
    }

    private static MacRect ParseViewBox(XElement root, float fallbackW, float fallbackH)
    {
        string? raw = GetAttributeValue(root, "viewBox");
        if (!string.IsNullOrWhiteSpace(raw))
        {
            List<float> nums = ParseFloatList(raw!);
            if (nums.Count >= 4 && nums[2] > 0f && nums[3] > 0f)
                return new MacRect(nums[0], nums[1], nums[2], nums[3]);
        }

        if (fallbackW > 0f && fallbackH > 0f)
            return new MacRect(0f, 0f, fallbackW, fallbackH);

        return new MacRect(0f, 0f, 24f, 24f);
    }

    private static float ParseGradientCoord(string? raw, bool userSpace, float defaultValue)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return defaultValue;

        string s = raw!.Trim();
        if (s.EndsWith("%", StringComparison.Ordinal))
        {
            if (float.TryParse(s.Substring(0, s.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float pct))
                return pct / 100f;
            return defaultValue;
        }

        if (TryParseLength(s, out float value))
            return value;

        return defaultValue;
    }

    private static float ParseOffset(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return 0f;

        string s = raw!.Trim();
        if (s.EndsWith("%", StringComparison.Ordinal))
        {
            if (float.TryParse(s.Substring(0, s.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float pct))
                return MathHelper.Clamp(pct / 100f, 0f, 1f);
            return 0f;
        }

        if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float val))
            return MathHelper.Clamp(val, 0f, 1f);

        return 0f;
    }

    private static List<SvgTransformOp> ParseTransforms(string? raw)
    {
        var ops = new List<SvgTransformOp>();
        if (string.IsNullOrWhiteSpace(raw))
            return ops;

        string src = raw!;
        int pos = 0;
        while (pos < src.Length)
        {
            while (pos < src.Length && (char.IsWhiteSpace(src[pos]) || src[pos] == ','))
                pos++;

            int nameStart = pos;
            while (pos < src.Length && char.IsLetter(src[pos]))
                pos++;

            if (pos == nameStart)
            {
                pos++;
                continue;
            }

            string name = src.Substring(nameStart, pos - nameStart);
            while (pos < src.Length && char.IsWhiteSpace(src[pos]))
                pos++;

            if (pos >= src.Length || src[pos] != '(')
                continue;

            int argStart = pos + 1;
            int argEnd = src.IndexOf(')', argStart);
            if (argEnd < 0)
                break;

            string argText = src.Substring(argStart, argEnd - argStart);
            pos = argEnd + 1;

            List<float> args = ParseFloatList(argText);
            if (args.Count == 0)
                continue;

            if (string.Equals(name, "translate", StringComparison.OrdinalIgnoreCase))
            {
                float tx = args[0];
                float ty = args.Count > 1 ? args[1] : 0f;
                if (IsFinite(tx) && IsFinite(ty))
                    ops.Add(new SvgTransformOp(SvgTransformKind.Translate, tx, ty, 0f));
            }
            else if (string.Equals(name, "translateX", StringComparison.OrdinalIgnoreCase))
            {
                float tx = args[0];
                if (IsFinite(tx))
                    ops.Add(new SvgTransformOp(SvgTransformKind.Translate, tx, 0f, 0f));
            }
            else if (string.Equals(name, "translateY", StringComparison.OrdinalIgnoreCase))
            {
                float ty = args[0];
                if (IsFinite(ty))
                    ops.Add(new SvgTransformOp(SvgTransformKind.Translate, 0f, ty, 0f));
            }
            else if (string.Equals(name, "scale", StringComparison.OrdinalIgnoreCase))
            {
                float sx = args[0];
                float sy = args.Count > 1 ? args[1] : sx;
                if (IsFinite(sx) && IsFinite(sy))
                    ops.Add(new SvgTransformOp(SvgTransformKind.Scale, sx, sy, 0f));
            }
            else if (string.Equals(name, "scaleX", StringComparison.OrdinalIgnoreCase))
            {
                float sx = args[0];
                if (IsFinite(sx))
                    ops.Add(new SvgTransformOp(SvgTransformKind.Scale, sx, 1f, 0f));
            }
            else if (string.Equals(name, "scaleY", StringComparison.OrdinalIgnoreCase))
            {
                float sy = args[0];
                if (IsFinite(sy))
                    ops.Add(new SvgTransformOp(SvgTransformKind.Scale, 1f, sy, 0f));
            }
            else if (string.Equals(name, "rotate", StringComparison.OrdinalIgnoreCase))
            {
                float angle = args[0];
                float cx = args.Count >= 3 ? args[1] : 0f;
                float cy = args.Count >= 3 ? args[2] : 0f;
                if (IsFinite(angle) && IsFinite(cx) && IsFinite(cy))
                    ops.Add(new SvgTransformOp(SvgTransformKind.Rotate, angle, cx, cy));
            }
            else if (string.Equals(name, "matrix", StringComparison.OrdinalIgnoreCase))
            {
                if (args.Count >= 6 &&
                    IsFinite(args[0]) && IsFinite(args[1]) &&
                    IsFinite(args[2]) && IsFinite(args[3]) &&
                    IsFinite(args[4]) && IsFinite(args[5]))
                {
                    ops.Add(new SvgTransformOp(
                        SvgTransformKind.Matrix,
                        new MacMatrix2D(args[0], args[1], args[2], args[3], args[4], args[5])));
                }
            }
            else if (string.Equals(name, "skewX", StringComparison.OrdinalIgnoreCase))
            {
                float angle = args[0];
                if (IsFinite(angle))
                {
                    MacMatrix2D m = MacMatrix2D.CreateSkewX(angle);
                    if (IsFinite(m.M21))
                        ops.Add(new SvgTransformOp(SvgTransformKind.SkewX, m));
                }
            }
            else if (string.Equals(name, "skewY", StringComparison.OrdinalIgnoreCase))
            {
                float angle = args[0];
                if (IsFinite(angle))
                {
                    MacMatrix2D m = MacMatrix2D.CreateSkewY(angle);
                    if (IsFinite(m.M12))
                        ops.Add(new SvgTransformOp(SvgTransformKind.SkewY, m));
                }
            }
        }

        return ops;
    }

    private static MacMatrix2D? ComposeTransformMatrix(List<SvgTransformOp> transforms)
    {
        if (transforms.Count == 0)
            return null;

        MacMatrix2D result = MacMatrix2D.Identity;
        for (int i = 0; i < transforms.Count; i++)
        {
            result = MacMatrix2D.Multiply(result, transforms[i].ToMatrix());
        }

        return result.IsIdentity ? null : result;
    }

    private static MacMatrix2D? CombineMatrices(MacMatrix2D? outer, MacMatrix2D? inner)
    {
        if (!outer.HasValue)
            return inner;
        if (!inner.HasValue)
            return outer;

        MacMatrix2D combined = MacMatrix2D.Multiply(outer.Value, inner.Value);
        return combined.IsIdentity ? null : combined;
    }

    private static MacVectorPath CreateRectPath(
        float x,
        float y,
        float w,
        float h,
        float rx,
        float ry,
        MacPathFillRule fillRule = MacPathFillRule.NonZero)
    {
        var path = new MacVectorPath { FillRule = fillRule };
        if (w <= 0f || h <= 0f)
            return path;

        float x2 = x + w;
        float y2 = y + h;

        if (rx > 0.001f && ry > 0.001f)
        {
            float clampedRx = MathHelper.Clamp(rx, 0f, w * 0.5f);
            float clampedRy = MathHelper.Clamp(ry, 0f, h * 0.5f);
            float kx = clampedRx * CircleBezierKappa;
            float ky = clampedRy * CircleBezierKappa;

            path.MoveTo(x + clampedRx, y);
            path.LineTo(x2 - clampedRx, y);
            path.CubicTo(x2 - clampedRx + kx, y, x2, y + clampedRy - ky, x2, y + clampedRy);
            path.LineTo(x2, y2 - clampedRy);
            path.CubicTo(x2, y2 - clampedRy + ky, x2 - clampedRx + kx, y2, x2 - clampedRx, y2);
            path.LineTo(x + clampedRx, y2);
            path.CubicTo(x + clampedRx - kx, y2, x, y2 - clampedRy + ky, x, y2 - clampedRy);
            path.LineTo(x, y + clampedRy);
            path.CubicTo(x, y + clampedRy - ky, x + clampedRx - kx, y, x + clampedRx, y);
            path.Close();
        }
        else
        {
            path.MoveTo(x, y);
            path.LineTo(x2, y);
            path.LineTo(x2, y2);
            path.LineTo(x, y2);
            path.Close();
        }

        return path;
    }

    private static MacVectorPath CreateEllipsePath(
        float cx,
        float cy,
        float rx,
        float ry,
        MacPathFillRule fillRule = MacPathFillRule.NonZero)
    {
        var path = new MacVectorPath { FillRule = fillRule };
        if (rx <= 0f || ry <= 0f)
            return path;

        float kx = rx * CircleBezierKappa;
        float ky = ry * CircleBezierKappa;

        path.MoveTo(cx + rx, cy);
        path.CubicTo(cx + rx, cy + ky, cx + kx, cy + ry, cx, cy + ry);
        path.CubicTo(cx - kx, cy + ry, cx - rx, cy + ky, cx - rx, cy);
        path.CubicTo(cx - rx, cy - ky, cx - kx, cy - ry, cx, cy - ry);
        path.CubicTo(cx + kx, cy - ry, cx + rx, cy - ky, cx + rx, cy);
        path.Close();

        return path;
    }

    private static MacVectorPath CreateLinePath(float x1, float y1, float x2, float y2)
    {
        var path = new MacVectorPath();
        path.MoveTo(x1, y1);
        path.LineTo(x2, y2);
        return path;
    }

    private static void AppendPathCommands(MacVectorPath target, MacVectorPath source, MacMatrix2D? matrix)
    {
        IReadOnlyList<MacPathCommand> commands = source.Commands;
        bool hasTransform = matrix.HasValue && !matrix.Value.IsIdentity;
        MacMatrix2D m = hasTransform ? matrix!.Value : MacMatrix2D.Identity;

        for (int i = 0; i < commands.Count; i++)
        {
            MacPathCommand cmd = commands[i];
            switch (cmd.Verb)
            {
                case MacPathVerb.MoveTo:
                    if (hasTransform)
                    {
                        MacPoint p = m.TransformPoint(new MacPoint(cmd.X1, cmd.Y1));
                        target.MoveTo(p.X, p.Y);
                    }
                    else
                    {
                        target.MoveTo(cmd.X1, cmd.Y1);
                    }
                    break;

                case MacPathVerb.LineTo:
                    if (hasTransform)
                    {
                        MacPoint p = m.TransformPoint(new MacPoint(cmd.X1, cmd.Y1));
                        target.LineTo(p.X, p.Y);
                    }
                    else
                    {
                        target.LineTo(cmd.X1, cmd.Y1);
                    }
                    break;

                case MacPathVerb.QuadTo:
                    if (hasTransform)
                    {
                        MacPoint p1 = m.TransformPoint(new MacPoint(cmd.X1, cmd.Y1));
                        MacPoint p2 = m.TransformPoint(new MacPoint(cmd.X2, cmd.Y2));
                        target.QuadTo(p1.X, p1.Y, p2.X, p2.Y);
                    }
                    else
                    {
                        target.QuadTo(cmd.X1, cmd.Y1, cmd.X2, cmd.Y2);
                    }
                    break;

                case MacPathVerb.CubicTo:
                    if (hasTransform)
                    {
                        MacPoint p1 = m.TransformPoint(new MacPoint(cmd.X1, cmd.Y1));
                        MacPoint p2 = m.TransformPoint(new MacPoint(cmd.X2, cmd.Y2));
                        MacPoint p3 = m.TransformPoint(new MacPoint(cmd.X3, cmd.Y3));
                        target.CubicTo(p1.X, p1.Y, p2.X, p2.Y, p3.X, p3.Y);
                    }
                    else
                    {
                        target.CubicTo(cmd.X1, cmd.Y1, cmd.X2, cmd.Y2, cmd.X3, cmd.Y3);
                    }
                    break;

                case MacPathVerb.Close:
                    target.Close();
                    break;
            }
        }
    }

    private static MacVectorPath? ParsePointsPath(string? pointsRaw, bool close)
    {
        if (string.IsNullOrWhiteSpace(pointsRaw))
            return null;

        List<float> coords = ParseFloatList(pointsRaw!);
        if (coords.Count < 4)
            return null;

        var path = new MacVectorPath();
        path.MoveTo(coords[0], coords[1]);
        for (int i = 2; i + 1 < coords.Count; i += 2)
        {
            path.LineTo(coords[i], coords[i + 1]);
        }

        if (close)
            path.Close();

        return path;
    }

    private static List<float> ParseFloatList(string text)
    {
        var list = new List<float>();
        int i = 0;
        int len = text.Length;
        while (i < len)
        {
            while (i < len && (text[i] == ' ' || text[i] == '\t' || text[i] == '\r' || text[i] == '\n' || text[i] == ','))
                i++;

            if (i >= len)
                break;

            int start = i;
            if (text[i] == '+' || text[i] == '-')
                i++;

            bool hasDigits = false;
            while (i < len && text[i] >= '0' && text[i] <= '9')
            {
                hasDigits = true;
                i++;
            }

            if (i < len && text[i] == '.')
            {
                i++;
                while (i < len && text[i] >= '0' && text[i] <= '9')
                {
                    hasDigits = true;
                    i++;
                }
            }

            if (hasDigits && i < len && (text[i] == 'e' || text[i] == 'E'))
            {
                int mark = i;
                i++;
                if (i < len && (text[i] == '+' || text[i] == '-'))
                    i++;
                int expStart = i;
                while (i < len && text[i] >= '0' && text[i] <= '9')
                    i++;
                if (i == expStart)
                    i = mark;
            }

            if (!hasDigits)
            {
                i++;
                continue;
            }

            string token = text.Substring(start, i - start);
            if (float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float val))
                list.Add(val);
        }

        return list;
    }

    private static Dictionary<string, string>? ParseInlineStyle(string? styleText)
    {
        if (string.IsNullOrWhiteSpace(styleText))
            return null;

        Dictionary<string, string>? dict = null;
        string[] parts = styleText!.Split(';');
        for (int i = 0; i < parts.Length; i++)
        {
            string entry = parts[i].Trim();
            if (entry.Length == 0)
                continue;

            int colon = entry.IndexOf(':');
            if (colon <= 0 || colon >= entry.Length - 1)
                continue;

            string key = entry.Substring(0, colon).Trim();
            string val = entry.Substring(colon + 1).Trim();
            if (key.Length == 0)
                continue;

            dict ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            dict[key] = val;
        }

        return dict;
    }

    private static string? GetAttributeValue(XElement el, string localName)
    {
        foreach (XAttribute attr in el.Attributes())
        {
            if (string.Equals(attr.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase))
                return attr.Value;
        }

        return null;
    }

    private static string? GetAttrOrStyle(XElement el, Dictionary<string, string>? inlineStyle, string name)
    {
        if (inlineStyle != null && inlineStyle.TryGetValue(name, out string? styleVal))
            return styleVal;

        return GetAttributeValue(el, name);
    }

    private static float ParseLengthAttribute(XElement el, string name, float defaultValue)
    {
        return TryParseLength(GetAttributeValue(el, name), out float val) ? val : defaultValue;
    }

    private static bool TryParseLength(string? raw, out float value)
    {
        value = 0f;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string s = raw!.Trim();
        int end = s.Length;
        while (end > 0 && (char.IsLetter(s[end - 1]) || s[end - 1] == '%'))
            end--;

        if (end <= 0)
            return false;

        string numPart = s.Substring(0, end);
        return float.TryParse(numPart, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryParseFloat(string? raw, out float value)
    {
        value = 0f;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        return float.TryParse(raw!.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryParseColor(string? raw, out MacColor color)
    {
        color = MacColor.Transparent;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string s = raw!.Trim();
        if (string.Equals(s, "transparent", StringComparison.OrdinalIgnoreCase))
        {
            color = MacColor.Transparent;
            return true;
        }

        if (s[0] == '#')
        {
            string hex = s.Substring(1);
            if (hex.Length == 3)
            {
                if (TryParseHexNibble(hex[0], out byte r) &&
                    TryParseHexNibble(hex[1], out byte g) &&
                    TryParseHexNibble(hex[2], out byte b))
                {
                    color = MacColor.FromRgb((byte)(r * 17), (byte)(g * 17), (byte)(b * 17));
                    return true;
                }
                return false;
            }

            if (hex.Length == 4)
            {
                if (TryParseHexNibble(hex[0], out byte r) &&
                    TryParseHexNibble(hex[1], out byte g) &&
                    TryParseHexNibble(hex[2], out byte b) &&
                    TryParseHexNibble(hex[3], out byte a))
                {
                    color = MacColor.FromArgb((byte)(a * 17), (byte)(r * 17), (byte)(g * 17), (byte)(b * 17));
                    return true;
                }
                return false;
            }

            if (hex.Length == 6)
            {
                if (uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
                {
                    color = MacColor.FromUInt32(0xFF000000u | rgb);
                    return true;
                }
                return false;
            }

            if (hex.Length == 8)
            {
                // CSS / SVG 8-digit hex is #RRGGBBAA
                if (uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgba))
                {
                    byte r = (byte)((rgba >> 24) & 0xFF);
                    byte g = (byte)((rgba >> 16) & 0xFF);
                    byte b = (byte)((rgba >> 8) & 0xFF);
                    byte a = (byte)(rgba & 0xFF);
                    color = MacColor.FromArgb(a, r, g, b);
                    return true;
                }
                return false;
            }

            return false;
        }

        if (s.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) ||
            s.StartsWith("rgba(", StringComparison.OrdinalIgnoreCase))
        {
            int open = s.IndexOf('(');
            int close = s.LastIndexOf(')');
            if (open > 0 && close > open)
            {
                string inner = s.Substring(open + 1, close - open - 1);
                string[] parts = inner.Split(new[] { ',', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 3 &&
                    TryParseRgbChannel(parts[0], out byte r) &&
                    TryParseRgbChannel(parts[1], out byte g) &&
                    TryParseRgbChannel(parts[2], out byte b))
                {
                    byte a = 255;
                    if (parts.Length >= 4)
                    {
                        string alphaToken = parts[3].Trim();
                        if (alphaToken.EndsWith("%", StringComparison.Ordinal))
                        {
                            if (float.TryParse(alphaToken.Substring(0, alphaToken.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float pct))
                                a = (byte)Math.Round(MathHelper.Clamp(pct / 100f, 0f, 1f) * 255f);
                        }
                        else if (float.TryParse(alphaToken, NumberStyles.Float, CultureInfo.InvariantCulture, out float alphaF))
                        {
                            a = alphaF <= 1f
                                ? (byte)Math.Round(MathHelper.Clamp(alphaF, 0f, 1f) * 255f)
                                : (byte)Math.Round(MathHelper.Clamp(alphaF, 0f, 255f));
                        }
                    }

                    color = MacColor.FromArgb(a, r, g, b);
                    return true;
                }
            }

            return false;
        }

        return NamedColors.TryGetValue(s, out color);
    }

    private static bool TryParseRgbChannel(string token, out byte channel)
    {
        channel = 0;
        string s = token.Trim();
        if (s.EndsWith("%", StringComparison.Ordinal))
        {
            if (float.TryParse(s.Substring(0, s.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float pct))
            {
                channel = (byte)Math.Round(MathHelper.Clamp(pct / 100f, 0f, 1f) * 255f);
                return true;
            }
            return false;
        }

        if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
        {
            channel = (byte)Math.Round(MathHelper.Clamp(v, 0f, 255f));
            return true;
        }

        return false;
    }

    private static bool TryParseHexNibble(char ch, out byte value)
    {
        if (ch >= '0' && ch <= '9') { value = (byte)(ch - '0'); return true; }
        if (ch >= 'a' && ch <= 'f') { value = (byte)(ch - 'a' + 10); return true; }
        if (ch >= 'A' && ch <= 'F') { value = (byte)(ch - 'A' + 10); return true; }
        value = 0;
        return false;
    }

    private static MacRect ComputePathBounds(MacVectorPath path)
    {
        if (path.Commands.Count == 0)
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

        IReadOnlyList<MacPathCommand> commands = path.Commands;
        for (int i = 0; i < commands.Count; i++)
        {
            MacPathCommand cmd = commands[i];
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
            ? new MacRect(minX, minY, Math.Max(0f, maxX - minX), Math.Max(0f, maxY - minY))
            : MacRect.Empty;
    }

    private static readonly Dictionary<string, MacColor> NamedColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = MacColor.FromRgb(0, 0, 0),
        ["white"] = MacColor.FromRgb(255, 255, 255),
        ["red"] = MacColor.FromRgb(255, 0, 0),
        ["green"] = MacColor.FromRgb(0, 128, 0),
        ["lime"] = MacColor.FromRgb(0, 255, 0),
        ["blue"] = MacColor.FromRgb(0, 0, 255),
        ["yellow"] = MacColor.FromRgb(255, 255, 0),
        ["cyan"] = MacColor.FromRgb(0, 255, 255),
        ["aqua"] = MacColor.FromRgb(0, 255, 255),
        ["magenta"] = MacColor.FromRgb(255, 0, 255),
        ["fuchsia"] = MacColor.FromRgb(255, 0, 255),
        ["gray"] = MacColor.FromRgb(128, 128, 128),
        ["grey"] = MacColor.FromRgb(128, 128, 128),
        ["silver"] = MacColor.FromRgb(192, 192, 192),
        ["darkgray"] = MacColor.FromRgb(169, 169, 169),
        ["darkgrey"] = MacColor.FromRgb(169, 169, 169),
        ["lightgray"] = MacColor.FromRgb(211, 211, 211),
        ["lightgrey"] = MacColor.FromRgb(211, 211, 211),
        ["orange"] = MacColor.FromRgb(255, 165, 0),
        ["gold"] = MacColor.FromRgb(255, 215, 0),
        ["purple"] = MacColor.FromRgb(128, 0, 128),
        ["indigo"] = MacColor.FromRgb(75, 0, 130),
        ["violet"] = MacColor.FromRgb(238, 130, 238),
        ["pink"] = MacColor.FromRgb(255, 192, 203),
        ["coral"] = MacColor.FromRgb(255, 127, 80),
        ["teal"] = MacColor.FromRgb(0, 128, 128),
        ["navy"] = MacColor.FromRgb(0, 0, 128),
        ["maroon"] = MacColor.FromRgb(128, 0, 0),
        ["olive"] = MacColor.FromRgb(128, 128, 0),
        ["brown"] = MacColor.FromRgb(165, 42, 42)
    };

    // -------------------------------------------------------------------------
    // Internal Document Model Types
    // -------------------------------------------------------------------------

    private enum SvgPaintKind
    {
        None = 0,
        Color = 1,
        Url = 2,
        CurrentColor = 3
    }

    private readonly struct SvgPaint
    {
        public static readonly SvgPaint None = new(SvgPaintKind.None, MacColor.Transparent, null);
        public static readonly SvgPaint CurrentColor = new(SvgPaintKind.CurrentColor, MacColor.Transparent, null);

        private SvgPaint(SvgPaintKind kind, MacColor color, string? referenceId)
        {
            Kind = kind;
            Color = color;
            ReferenceId = referenceId;
        }

        public SvgPaintKind Kind { get; }
        public MacColor Color { get; }
        public string? ReferenceId { get; }

        public static SvgPaint FromColor(MacColor color) => new(SvgPaintKind.Color, color, null);
        public static SvgPaint FromUrl(string id) => new(SvgPaintKind.Url, MacColor.Transparent, id);
    }

    private struct SvgStyleState
    {
        public SvgPaint Fill;
        public SvgPaint Stroke;
        public float StrokeWidth;
        public float Opacity;
        public float FillOpacity;
        public float StrokeOpacity;
        public MacPathFillRule FillRule;
        public MacStrokeCap StrokeCap;
        public MacStrokeJoin StrokeJoin;
        public float StrokeMiterLimit;
        public float[]? StrokeDashArray;
        public float StrokeDashOffset;
        public bool RoundCap;
        public bool HasExplicitStrokeStyle;

        public readonly bool NeedsVectorStroke =>
            HasExplicitStrokeStyle ||
            (StrokeDashArray != null && StrokeDashArray.Length > 0) ||
            Stroke.Kind == SvgPaintKind.Url;

        public readonly bool HasActiveVectorStroke =>
            Stroke.Kind != SvgPaintKind.None &&
            StrokeWidth > 0.0001f &&
            NeedsVectorStroke;
    }

    private enum SvgTransformKind
    {
        Translate,
        Scale,
        Rotate,
        Matrix,
        SkewX,
        SkewY
    }

    private readonly struct SvgTransformOp
    {
        public SvgTransformOp(SvgTransformKind kind, float a, float b, float c)
        {
            Kind = kind;
            A = a;
            B = b;
            C = c;
            Matrix = MacMatrix2D.Identity;
        }

        public SvgTransformOp(SvgTransformKind kind, MacMatrix2D matrix)
        {
            Kind = kind;
            A = 0f;
            B = 0f;
            C = 0f;
            Matrix = matrix;
        }

        public SvgTransformKind Kind { get; }
        public float A { get; }
        public float B { get; }
        public float C { get; }
        public MacMatrix2D Matrix { get; }

        public MacMatrix2D ToMatrix()
        {
            return Kind switch
            {
                SvgTransformKind.Translate => MacMatrix2D.CreateTranslation(A, B),
                SvgTransformKind.Scale => MacMatrix2D.CreateScale(A, B),
                SvgTransformKind.Rotate => Math.Abs(B) > 0.0001f || Math.Abs(C) > 0.0001f
                    ? MacMatrix2D.Multiply(
                        MacMatrix2D.CreateTranslation(B, C),
                        MacMatrix2D.Multiply(
                            MacMatrix2D.CreateRotation(A),
                            MacMatrix2D.CreateTranslation(-B, -C)))
                    : MacMatrix2D.CreateRotation(A),
                SvgTransformKind.Matrix => Matrix,
                SvgTransformKind.SkewX => Matrix,
                SvgTransformKind.SkewY => Matrix,
                _ => MacMatrix2D.Identity
            };
        }
    }

    private sealed class SvgGradientDef
    {
        public SvgGradientDef(
            string id,
            bool isRadial,
            bool userSpaceOnUse,
            float x1,
            float y1,
            float x2,
            float y2,
            float cx,
            float cy,
            float r,
            List<MacGradientStop> stops,
            string? hrefId)
        {
            Id = id;
            IsRadial = isRadial;
            UserSpaceOnUse = userSpaceOnUse;
            X1 = x1;
            Y1 = y1;
            X2 = x2;
            Y2 = y2;
            Cx = cx;
            Cy = cy;
            R = r;
            Stops = stops;
            HrefId = hrefId;
        }

        public string Id { get; }
        public bool IsRadial { get; }
        public bool UserSpaceOnUse { get; }
        public float X1 { get; }
        public float Y1 { get; }
        public float X2 { get; }
        public float Y2 { get; }
        public float Cx { get; }
        public float Cy { get; }
        public float R { get; }
        public List<MacGradientStop> Stops { get; }
        public string? HrefId { get; }
    }

    private sealed class SvgClipPathDef
    {
        public SvgClipPathDef(
            string id,
            MacVectorPath path,
            MacRect fallbackRect,
            float fallbackCornerRadius,
            bool objectBoundingBox)
        {
            Id = id;
            Path = path;
            FallbackRect = fallbackRect;
            FallbackCornerRadius = fallbackCornerRadius;
            ObjectBoundingBox = objectBoundingBox;
        }

        public string Id { get; }
        public MacVectorPath Path { get; }
        public MacRect FallbackRect { get; }
        public float FallbackCornerRadius { get; }
        public bool ObjectBoundingBox { get; }
    }

    private enum SvgNodeKind
    {
        Group,
        Path,
        Rect,
        Ellipse,
        Line
    }

    private sealed class SvgRenderNode
    {
        private SvgRenderNode(
            SvgNodeKind kind,
            SvgStyleState style,
            float localOpacity,
            List<SvgTransformOp> transforms,
            string? clipPathId,
            MacBlendMode blendMode)
        {
            Kind = kind;
            Style = style;
            LocalOpacity = localOpacity;
            Transforms = transforms;
            ClipPathId = clipPathId;
            BlendMode = blendMode;
            Children = new List<SvgRenderNode>();
        }

        public SvgNodeKind Kind { get; }
        public SvgStyleState Style { get; }
        public float LocalOpacity { get; }
        public List<SvgTransformOp> Transforms { get; }
        public string? ClipPathId { get; }
        public MacBlendMode BlendMode { get; }
        public List<SvgRenderNode> Children { get; private set; }
        public MacVectorPath? Path { get; private set; }
        public MacRect Bounds { get; private set; }
        public float Rx { get; private set; }
        public float Ry { get; private set; }
        public float X1 { get; private set; }
        public float Y1 { get; private set; }
        public float X2 { get; private set; }
        public float Y2 { get; private set; }

        public static SvgRenderNode CreateGroup(
            List<SvgRenderNode> children,
            SvgStyleState style,
            float localOpacity,
            List<SvgTransformOp> transforms,
            string? clipPathId,
            MacBlendMode blendMode)
        {
            return new SvgRenderNode(SvgNodeKind.Group, style, localOpacity, transforms, clipPathId, blendMode)
            {
                Children = children,
                Bounds = ComputeGroupBounds(children)
            };
        }

        public static SvgRenderNode CreatePath(
            MacVectorPath path,
            MacRect bounds,
            SvgStyleState style,
            float localOpacity,
            List<SvgTransformOp> transforms,
            string? clipPathId,
            MacBlendMode blendMode)
        {
            return new SvgRenderNode(SvgNodeKind.Path, style, localOpacity, transforms, clipPathId, blendMode)
            {
                Path = path,
                Bounds = bounds
            };
        }

        public static SvgRenderNode CreateRect(
            MacRect bounds,
            float rx,
            float ry,
            MacVectorPath? vectorPath,
            SvgStyleState style,
            float localOpacity,
            List<SvgTransformOp> transforms,
            string? clipPathId,
            MacBlendMode blendMode)
        {
            return new SvgRenderNode(SvgNodeKind.Rect, style, localOpacity, transforms, clipPathId, blendMode)
            {
                Bounds = bounds,
                Rx = rx,
                Ry = ry,
                Path = vectorPath
            };
        }

        public static SvgRenderNode CreateEllipse(
            MacRect bounds,
            MacVectorPath? vectorPath,
            SvgStyleState style,
            float localOpacity,
            List<SvgTransformOp> transforms,
            string? clipPathId,
            MacBlendMode blendMode)
        {
            return new SvgRenderNode(SvgNodeKind.Ellipse, style, localOpacity, transforms, clipPathId, blendMode)
            {
                Bounds = bounds,
                Path = vectorPath
            };
        }

        public static SvgRenderNode CreateLine(
            float x1,
            float y1,
            float x2,
            float y2,
            MacVectorPath? vectorPath,
            SvgStyleState style,
            float localOpacity,
            List<SvgTransformOp> transforms,
            string? clipPathId,
            MacBlendMode blendMode)
        {
            float minX = Math.Min(x1, x2);
            float minY = Math.Min(y1, y2);
            return new SvgRenderNode(SvgNodeKind.Line, style, localOpacity, transforms, clipPathId, blendMode)
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Path = vectorPath,
                Bounds = new MacRect(minX, minY, Math.Abs(x2 - x1), Math.Abs(y2 - y1))
            };
        }

        private static MacRect ComputeGroupBounds(List<SvgRenderNode> children)
        {
            bool hasBounds = false;
            float minX = float.MaxValue;
            float minY = float.MaxValue;
            float maxX = float.MinValue;
            float maxY = float.MinValue;

            for (int i = 0; i < children.Count; i++)
            {
                MacRect b = children[i].Bounds;
                if (b.Width <= 0f && b.Height <= 0f)
                    continue;

                if (!hasBounds)
                {
                    minX = b.X;
                    minY = b.Y;
                    maxX = b.X + b.Width;
                    maxY = b.Y + b.Height;
                    hasBounds = true;
                }
                else
                {
                    if (b.X < minX) minX = b.X;
                    if (b.Y < minY) minY = b.Y;
                    if (b.X + b.Width > maxX) maxX = b.X + b.Width;
                    if (b.Y + b.Height > maxY) maxY = b.Y + b.Height;
                }
            }

            return hasBounds
                ? new MacRect(minX, minY, Math.Max(0f, maxX - minX), Math.Max(0f, maxY - minY))
                : MacRect.Empty;
        }
    }
}

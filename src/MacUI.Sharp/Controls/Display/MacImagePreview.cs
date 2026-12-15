using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Apple macOS Quick Look lightbox overlay for inspecting images with interactive zoom, 90-degree rotation,
/// drag panning, scroll-wheel zoom, and a frosted Liquid Glass floating bottom pill action bar.
/// </summary>
public class MacImagePreview : MacElement
{
    public const float MinZoom = 0.25f;
    public const float MaxZoom = 5.0f;

    private const float ZoomStepFactor = 1.25f;
    private const float HeaderBarHeight = 34f;
    private const float PillBarHeight = 40f;
    private const float PillBarBottomMargin = 22f;

    private enum PreviewAction
    {
        None = 0,
        ZoomOut,
        ResetZoom,
        ZoomIn,
        RotateRight,
        Close,
        HeaderClose
    }

    private MacImageSource? _source;
    private string? _title;
    private float _zoomFactor = 1.0f;
    private float _rotationDegrees;
    private float _panX;
    private float _panY;

    private PreviewAction _hoveredAction = PreviewAction.None;
    private PreviewAction _pressedAction = PreviewAction.None;
    private bool _draggingImage;
    private MacPoint _dragLastPoint;
    private bool _pressedOnScrim;

    public event Action? DismissRequested;

    public MacImagePreview(MacImageSource? source = null, string? title = null)
    {
        _source = source;
        _title = title;
        IsFocusable = true;
    }

    public MacImageSource? Source
    {
        get => _source;
        set
        {
            if (ReferenceEquals(_source, value)) return;
            _source = value;
            InvalidateVisual();
        }
    }

    public string? Title
    {
        get => _title;
        set
        {
            if (string.Equals(_title, value, StringComparison.Ordinal)) return;
            _title = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Current zoom scale factor, clamped strictly to <c>[0.25, 5.0]</c>.
    /// </summary>
    public float ZoomFactor
    {
        get => _zoomFactor;
        set
        {
            float clamped = MathHelper.Clamp(value, MinZoom, MaxZoom);
            if (Math.Abs(_zoomFactor - clamped) < 0.0001f) return;
            _zoomFactor = clamped;
            if (_zoomFactor <= 1.001f)
            {
                _panX = 0f;
                _panY = 0f;
            }
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Clockwise rotation angle in degrees.
    /// </summary>
    public float RotationDegrees
    {
        get => _rotationDegrees;
        set
        {
            float normalized = value % 360f;
            if (normalized < 0f) normalized += 360f;
            if (Math.Abs(_rotationDegrees - normalized) < 0.001f) return;
            _rotationDegrees = normalized;
            InvalidateVisual();
        }
    }

    public void ZoomIn()
    {
        ZoomFactor = _zoomFactor * ZoomStepFactor;
    }

    public void ZoomOut()
    {
        ZoomFactor = _zoomFactor / ZoomStepFactor;
    }

    public void RotateRight()
    {
        RotationDegrees = (_rotationDegrees + 90f) % 360f;
    }

    public void ResetTransform()
    {
        _zoomFactor = 1.0f;
        _rotationDegrees = 0f;
        _panX = 0f;
        _panY = 0f;
        InvalidateVisual();
    }

    public void RequestDismiss()
    {
        DismissRequested?.Invoke();
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (_draggingImage)
        {
            _panX += e.Position.X - _dragLastPoint.X;
            _panY += e.Position.Y - _dragLastPoint.Y;
            _dragLastPoint = e.Position;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        PreviewAction hit = HitTestAction(e.Position);
        if (_hoveredAction != hit)
        {
            _hoveredAction = hit;
            InvalidateVisual();
        }

        Cursor = hit != PreviewAction.None ? MacCursorType.Hand : MacCursorType.Arrow;
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_hoveredAction != PreviewAction.None)
        {
            _hoveredAction = PreviewAction.None;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        PreviewAction hit = HitTestAction(e.Position);
        if (hit != PreviewAction.None)
        {
            _pressedAction = hit;
            _pressedOnScrim = false;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        // Clicking inside the bottom pill bar (between buttons) should not dismiss the lightbox.
        if (ComputePillBarRect().Contains(e.Position) || ComputeHeaderPillRect().Contains(e.Position))
        {
            e.Handled = true;
            return;
        }

        MacRect stage = ComputeStageRect();
        if (_source != null && stage.Contains(e.Position))
        {
            if (e.ClickCount >= 2)
            {
                if (Math.Abs(_zoomFactor - 1f) < 0.05f)
                    ZoomFactor = 2.0f;
                else
                    ResetTransform();

                e.Handled = true;
                return;
            }

            if (_zoomFactor > 1.001f)
            {
                _draggingImage = true;
                _dragLastPoint = e.Position;
                _pressedOnScrim = false;
                e.Handled = true;
                return;
            }
        }

        // Clicking outside the image or toolbar on the dark backdrop scrim dismisses Quick Look.
        _pressedOnScrim = true;
        e.Handled = true;
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_draggingImage)
        {
            _draggingImage = false;
            e.Handled = true;
            return;
        }

        if (_pressedAction != PreviewAction.None)
        {
            PreviewAction target = _pressedAction;
            _pressedAction = PreviewAction.None;
            e.Handled = true;
            InvalidateVisual();

            if (HitTestAction(e.Position) == target)
            {
                ExecuteAction(target);
            }
            return;
        }

        if (_pressedOnScrim)
        {
            _pressedOnScrim = false;
            e.Handled = true;

            if (!ComputePillBarRect().Contains(e.Position) &&
                !ComputeHeaderPillRect().Contains(e.Position) &&
                HitTestAction(e.Position) == PreviewAction.None)
            {
                RequestDismiss();
            }
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = _draggingImage || _pressedAction != PreviewAction.None || _pressedOnScrim;
        _draggingImage = false;
        _pressedAction = PreviewAction.None;
        _pressedOnScrim = false;
        if (changed)
            InvalidateVisual();
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (e.DeltaY > 0.001f)
        {
            ZoomIn();
            e.Handled = true;
        }
        else if (e.DeltaY < -0.001f)
        {
            ZoomOut();
            e.Handled = true;
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        switch (e.Key)
        {
            case MacKey.Escape:
                e.Handled = true;
                RequestDismiss();
                break;

            case MacKey.R:
                e.Handled = true;
                RotateRight();
                break;

            case MacKey.D0:
                e.Handled = true;
                ResetTransform();
                break;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 720f : availableSize.Width;
        float h = float.IsInfinity(availableSize.Height) ? 520f : availableSize.Height;
        return new MacSize(Math.Max(320f, w), Math.Max(240f, h));
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;

        // 1. Photorealistic Quick Look dark backdrop scrim
        MacColor scrim = ApplyElementOpacity(MacColor.FromRgba(12, 14, 18, theme.IsDark ? 0.86 : 0.76));
        canvas.DrawRect(Bounds, new MacSolidBrush(scrim));

        // 2. Centered image viewport with zoom, rotation, and pan transforms
        MacRect stageRect = ComputeStageRect();
        if (!stageRect.IsEmpty)
        {
            RenderImageStage(canvas, stageRect, theme);
        }

        // 3. Top floating Quick Look title pill & top-right glass close button
        RenderHeaderBar(canvas, theme);

        // 4. Frosted bottom pill action bar (Zoom- / 100% / Zoom+ / Rotate / Close)
        RenderBottomActionPill(canvas, theme);
    }

    private void RenderImageStage(IMacCanvas canvas, MacRect stageRect, MacTheme theme)
    {
        if (_source == null)
        {
            MacCornerRadius placeholderRadius = new(14f);
            MacRect box = new(
                stageRect.CenterX - Math.Min(160f, stageRect.Width * 0.35f),
                stageRect.CenterY - Math.Min(110f, stageRect.Height * 0.35f),
                Math.Min(320f, stageRect.Width * 0.7f),
                Math.Min(220f, stageRect.Height * 0.7f));

            canvas.DrawRoundRect(
                box,
                placeholderRadius,
                new MacSolidBrush(ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.08))),
                stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.16)),
                strokeWidth: 1f,
                squircle: true);

            MacTextStyle emptyStyle = theme.Typography.GetStyle(
                MacTypographyRole.Callout,
                ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.65)),
                MacTextAlignment.Center) with
            {
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText("No Image Selected", box, emptyStyle);
            return;
        }

        canvas.Save();
        try
        {
            canvas.ClipRect(stageRect);

            canvas.Translate(stageRect.CenterX + _panX, stageRect.CenterY + _panY);
            if (Math.Abs(_rotationDegrees) > 0.001f)
            {
                canvas.Rotate(_rotationDegrees);
            }

            if (Math.Abs(_zoomFactor - 1f) > 0.001f)
            {
                canvas.Scale(_zoomFactor, _zoomFactor);
            }

            MacRect localDest = new(
                -(stageRect.Width * 0.5f),
                -(stageRect.Height * 0.5f),
                stageRect.Width,
                stageRect.Height);

            canvas.DrawImage(
                _source,
                localDest,
                MacImageStretch.Uniform,
                EffectiveOpacity,
                new MacCornerRadius(10f),
                squircle: true);
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderHeaderBar(IMacCanvas canvas, MacTheme theme)
    {
        string displayTitle = !string.IsNullOrWhiteSpace(_title)
            ? _title!
            : (!string.IsNullOrWhiteSpace(_source?.SourceName) ? _source!.SourceName! : "Quick Look");

        if (_source != null && _source.PixelWidth > 0 && _source.PixelHeight > 0)
        {
            displayTitle = string.Format(
                CultureInfo.InvariantCulture,
                "{0}  \u2022  {1} \u00D7 {2}",
                displayTitle,
                _source.PixelWidth,
                _source.PixelHeight);
        }

        MacRect headerPill = ComputeHeaderPillRect();
        if (!headerPill.IsEmpty)
        {
            MacCornerRadius pillRadius = new(headerPill.Height * 0.5f);
            MacBackdropBlurStyle headerGlass = CreateDarkGlassStyle();
            canvas.DrawShadow(headerPill, pillRadius, new MacBoxShadow(0f, 6f, 20f, 0f, MacColor.FromRgba(0, 0, 0, 0.36)), squircle: false);
            canvas.DrawBackdropBlur(headerPill, pillRadius, headerGlass, squircle: false);
            canvas.DrawRoundRect(
                headerPill,
                pillRadius,
                fill: null,
                stroke: ApplyElementOpacity(headerGlass.SpecularBorderColor),
                strokeWidth: 1f,
                squircle: false);

            MacTextStyle titleStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.92)),
                MacTextAlignment.Center) with
            {
                FontSize = 12.5f,
                Weight = MacFontWeight.Medium,
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText(displayTitle, headerPill.Deflate(new MacThickness(14f, 0f)), titleStyle);
        }

        // Top-right quick close circular button
        MacRect topCloseRect = ComputeHeaderCloseRect();
        if (!topCloseRect.IsEmpty)
        {
            MacCornerRadius circleRadius = new(topCloseRect.Width * 0.5f);
            MacBackdropBlurStyle closeGlass = CreateDarkGlassStyle();
            canvas.DrawBackdropBlur(topCloseRect, circleRadius, closeGlass, squircle: false);

            if (_hoveredAction == PreviewAction.HeaderClose || _pressedAction == PreviewAction.HeaderClose)
            {
                MacColor hl = _pressedAction == PreviewAction.HeaderClose
                    ? MacColor.FromRgba(255, 255, 255, 0.24)
                    : MacColor.FromRgba(255, 255, 255, 0.14);
                canvas.DrawEllipse(topCloseRect, new MacSolidBrush(ApplyElementOpacity(hl)));
            }

            canvas.DrawEllipse(
                topCloseRect,
                fill: null,
                stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.24)),
                strokeWidth: 1f);

            MacGlyphPaths.DrawGlyph(
                canvas,
                MacIconGlyph.Close,
                topCloseRect.Deflate(9f),
                ApplyElementOpacity(MacColor.White),
                strokeWidth: 1.75f);
        }
    }

    private void RenderBottomActionPill(IMacCanvas canvas, MacTheme theme)
    {
        MacRect pillRect = ComputePillBarRect();
        if (pillRect.IsEmpty)
            return;

        MacCornerRadius pillRadius = new(pillRect.Height * 0.5f);
        MacBackdropBlurStyle pillGlass = CreateDarkGlassStyle();

        // Elevated floating glass shadow + frosted backdrop + specular glass perimeter
        canvas.DrawShadow(
            pillRect,
            pillRadius,
            new MacBoxShadow(0f, 12f, 34f, 0f, MacColor.FromRgba(0, 0, 0, 0.52)),
            squircle: false);

        canvas.DrawBackdropBlur(pillRect, pillRadius, pillGlass, squircle: false);

        canvas.DrawRoundRect(
            pillRect,
            pillRadius,
            fill: null,
            stroke: ApplyElementOpacity(pillGlass.SpecularBorderColor),
            strokeWidth: 1.1f,
            squircle: false);

        if (pillGlass.TopSpecularHighlight.HasValue)
        {
            float inset = pillRect.Height * 0.5f;
            canvas.DrawLine(
                new MacPoint(pillRect.Left + inset, pillRect.Top + 0.9f),
                new MacPoint(pillRect.Right - inset, pillRect.Top + 0.9f),
                ApplyElementOpacity(pillGlass.TopSpecularHighlight.Value),
                1.1f,
                roundCap: true);
        }

        ComputePillActionRects(
            pillRect,
            out MacRect zoomOutRect,
            out MacRect resetRect,
            out MacRect zoomInRect,
            out float sep1X,
            out MacRect rotateRect,
            out float sep2X,
            out MacRect closeRect);

        bool canZoomOut = _zoomFactor > MinZoom + 0.005f;
        bool canZoomIn = _zoomFactor < MaxZoom - 0.005f;

        DrawPillButtonBackground(canvas, zoomOutRect, PreviewAction.ZoomOut, canZoomOut);
        DrawPillButtonBackground(canvas, resetRect, PreviewAction.ResetZoom, enabled: true);
        DrawPillButtonBackground(canvas, zoomInRect, PreviewAction.ZoomIn, canZoomIn);
        DrawPillButtonBackground(canvas, rotateRect, PreviewAction.RotateRight, enabled: true);
        DrawPillButtonBackground(canvas, closeRect, PreviewAction.Close, enabled: true);

        MacColor activeIcon = ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.94));
        MacColor disabledIcon = ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.34));

        // Zoom- glyph
        MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Minus, zoomOutRect.Deflate(8f), canZoomOut ? activeIcon : disabledIcon, strokeWidth: 1.8f);

        // 100% label button
        int zoomPercent = (int)Math.Round(_zoomFactor * 100f);
        string zoomLabel = string.Format(CultureInfo.InvariantCulture, "{0}%", zoomPercent);
        MacTextStyle percentStyle = theme.Typography.GetStyle(
            MacTypographyRole.Subheadline,
            activeIcon,
            MacTextAlignment.Center) with
        {
            FontSize = 12f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center
        };
        canvas.DrawText(zoomLabel, resetRect, percentStyle);

        // Zoom+ glyph
        MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Plus, zoomInRect.Deflate(8f), canZoomIn ? activeIcon : disabledIcon, strokeWidth: 1.8f);

        // Hairline separators inside glass pill
        MacColor sepColor = ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.20));
        float sepTop = pillRect.Top + 10f;
        float sepBottom = pillRect.Bottom - 10f;
        canvas.DrawLine(new MacPoint(sep1X, sepTop), new MacPoint(sep1X, sepBottom), sepColor, 1f, roundCap: false);
        canvas.DrawLine(new MacPoint(sep2X, sepTop), new MacPoint(sep2X, sepBottom), sepColor, 1f, roundCap: false);

        // Rotate Right glyph
        DrawRotateRightGlyph(canvas, rotateRect.Deflate(8f), activeIcon);

        // Close glyph
        MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Close, closeRect.Deflate(9f), activeIcon, strokeWidth: 1.8f);
    }

    private void DrawPillButtonBackground(IMacCanvas canvas, MacRect rect, PreviewAction action, bool enabled)
    {
        if (!enabled)
            return;

        bool pressed = _pressedAction == action;
        bool hovered = _hoveredAction == action;
        if (!pressed && !hovered)
            return;

        MacColor fill = pressed
            ? MacColor.FromRgba(255, 255, 255, 0.24)
            : MacColor.FromRgba(255, 255, 255, 0.14);

        canvas.DrawRoundRect(
            rect,
            new MacCornerRadius(rect.Height * 0.5f),
            new MacSolidBrush(ApplyElementOpacity(fill)),
            squircle: false);
    }

    private static void DrawRotateRightGlyph(IMacCanvas canvas, MacRect bounds, MacColor color)
    {
        if (bounds.IsEmpty)
            return;

        float size = Math.Min(bounds.Width, bounds.Height);
        float s = size / 24f;
        float ox = bounds.X + (bounds.Width - size) * 0.5f;
        float oy = bounds.Y + (bounds.Height - size) * 0.5f;

        float X(float v) => ox + (v * s);
        float Y(float v) => oy + (v * s);

        // Clockwise open circular arc from 225 deg around to 45 deg
        var path = new MacVectorPath();
        path.MoveTo(X(18.5f), Y(13.5f));
        path.CubicTo(X(18.0f), Y(17.4f), X(14.7f), Y(20.2f), X(10.8f), Y(19.9f));
        path.CubicTo(X(6.9f), Y(19.5f), X(4.1f), Y(16.1f), X(4.4f), Y(12.2f));
        path.CubicTo(X(4.7f), Y(8.2f), X(8.1f), Y(5.3f), X(12.1f), Y(5.5f));
        path.CubicTo(X(14.8f), Y(5.6f), X(17.1f), Y(7.1f), X(18.3f), Y(9.4f));

        // Arrowhead pointing clockwise at the arc tip
        path.MoveTo(X(19.0f), Y(5.2f));
        path.LineTo(X(18.6f), Y(9.6f));
        path.LineTo(X(14.2f), Y(9.1f));

        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: 1.75f, roundCap: true);
    }

    private static MacBackdropBlurStyle CreateDarkGlassStyle() =>
        new(
            BlurRadius: 34f,
            TintColor: MacColor.FromRgba(30, 34, 42, 0.78),
            SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.28),
            BorderThickness: 1f,
            NoiseOpacity: 0.025f,
            TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.36));

    private MacRect ComputeStageRect()
    {
        float topMargin = HeaderBarHeight + 30f;
        float bottomMargin = PillBarHeight + PillBarBottomMargin + 22f;
        float sideMargin = 32f;

        float w = Math.Max(0f, Bounds.Width - (sideMargin * 2f));
        float h = Math.Max(0f, Bounds.Height - topMargin - bottomMargin);
        return new MacRect(Bounds.X + sideMargin, Bounds.Y + topMargin, w, h);
    }

    private MacRect ComputeHeaderPillRect()
    {
        if (Bounds.Width < 180f || Bounds.Height < 120f)
            return MacRect.Empty;

        float maxPillW = Math.Max(120f, Math.Min(360f, Bounds.Width - 110f));
        return new MacRect(
            Bounds.CenterX - (maxPillW * 0.5f),
            Bounds.Y + 14f,
            maxPillW,
            HeaderBarHeight);
    }

    private MacRect ComputeHeaderCloseRect()
    {
        if (Bounds.Width < 100f || Bounds.Height < 80f)
            return MacRect.Empty;

        const float size = 32f;
        return new MacRect(Bounds.Right - size - 16f, Bounds.Y + 15f, size, size);
    }

    private MacRect ComputePillBarRect()
    {
        if (Bounds.Width < 220f || Bounds.Height < 90f)
            return MacRect.Empty;

        const float desiredWidth = 248f;
        float width = Math.Min(desiredWidth, Bounds.Width - 24f);
        return new MacRect(
            Bounds.CenterX - (width * 0.5f),
            Bounds.Bottom - PillBarBottomMargin - PillBarHeight,
            width,
            PillBarHeight);
    }

    private static void ComputePillActionRects(
        MacRect pillRect,
        out MacRect zoomOutRect,
        out MacRect resetRect,
        out MacRect zoomInRect,
        out float sep1X,
        out MacRect rotateRect,
        out float sep2X,
        out MacRect closeRect)
    {
        float btnH = pillRect.Height - 8f;
        float btnY = pillRect.Y + 4f;
        float padX = 6f;
        float iconBtnW = 34f;
        float sepGap = 9f;

        float resetW = Math.Max(46f, pillRect.Width - (padX * 2f) - (iconBtnW * 4f) - (sepGap * 2f) - 4f);
        float x = pillRect.X + padX;

        zoomOutRect = new MacRect(x, btnY, iconBtnW, btnH);
        x += iconBtnW + 2f;

        resetRect = new MacRect(x, btnY, resetW, btnH);
        x += resetW + 2f;

        zoomInRect = new MacRect(x, btnY, iconBtnW, btnH);
        x += iconBtnW + (sepGap * 0.5f);

        sep1X = x;
        x += sepGap * 0.5f;

        rotateRect = new MacRect(x, btnY, iconBtnW, btnH);
        x += iconBtnW + (sepGap * 0.5f);

        sep2X = x;
        x += sepGap * 0.5f;

        closeRect = new MacRect(x, btnY, Math.Max(28f, pillRect.Right - padX - x), btnH);
    }

    private PreviewAction HitTestAction(MacPoint point)
    {
        if (ComputeHeaderCloseRect().Contains(point))
            return PreviewAction.HeaderClose;

        MacRect pillRect = ComputePillBarRect();
        if (!pillRect.IsEmpty && pillRect.Contains(point))
        {
            ComputePillActionRects(
                pillRect,
                out MacRect zoomOutRect,
                out MacRect resetRect,
                out MacRect zoomInRect,
                out _,
                out MacRect rotateRect,
                out _,
                out MacRect closeRect);

            if (zoomOutRect.Contains(point)) return PreviewAction.ZoomOut;
            if (resetRect.Contains(point)) return PreviewAction.ResetZoom;
            if (zoomInRect.Contains(point)) return PreviewAction.ZoomIn;
            if (rotateRect.Contains(point)) return PreviewAction.RotateRight;
            if (closeRect.Contains(point)) return PreviewAction.Close;
        }

        return PreviewAction.None;
    }

    private void ExecuteAction(PreviewAction action)
    {
        switch (action)
        {
            case PreviewAction.ZoomOut:
                ZoomOut();
                break;

            case PreviewAction.ResetZoom:
                ResetTransform();
                break;

            case PreviewAction.ZoomIn:
                ZoomIn();
                break;

            case PreviewAction.RotateRight:
                RotateRight();
                break;

            case PreviewAction.Close:
            case PreviewAction.HeaderClose:
                RequestDismiss();
                break;
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Dialog;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_title))
            return _title!;
        if (!string.IsNullOrWhiteSpace(_source?.SourceName))
            return _source!.SourceName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Image Preview";
    }

    public override string? GetAccessibilityValue()
    {
        int zoomPercent = (int)Math.Round(_zoomFactor * 100f);
        if (Math.Abs(_rotationDegrees) > 0.5f)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}%, {1}\u00B0",
                zoomPercent,
                (int)Math.Round(_rotationDegrees));
        }

        return string.Format(CultureInfo.InvariantCulture, "{0}%", zoomPercent);
    }
}

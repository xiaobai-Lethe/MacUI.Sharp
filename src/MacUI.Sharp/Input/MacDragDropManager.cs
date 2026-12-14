using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Input;

/// <summary>
/// Full in-app and OS-integrated drag-and-drop session coordinator managing pointer-threshold
/// pending drags, live <see cref="MacElement.AllowDrop"/> target discovery, drag lifecycle hooks
/// (<see cref="MacElement.OnDragEnter"/>, <see cref="MacElement.OnDragOver"/>,
/// <see cref="MacElement.OnDragLeave"/>, <see cref="MacElement.OnDrop"/>), legacy
/// <see cref="MacElement.OnFilesDropped"/> bridging, and translucent macOS Liquid-Glass drag preview rendering.
/// </summary>
public sealed class MacDragDropManager
{
    private sealed class PendingDragState
    {
        public PendingDragState(
            MacElement source,
            MacPoint startPos,
            Func<MacDataObject> dataFactory,
            MacDragDropEffects allowedEffects,
            string? previewLabel,
            float thresholdDip)
        {
            Source = source;
            StartPosition = startPos;
            DataFactory = dataFactory;
            AllowedEffects = allowedEffects;
            PreviewLabel = previewLabel;
            ThresholdDip = thresholdDip;
        }

        public MacElement Source { get; }
        public MacPoint StartPosition { get; }
        public Func<MacDataObject> DataFactory { get; }
        public MacDragDropEffects AllowedEffects { get; }
        public string? PreviewLabel { get; }
        public float ThresholdDip { get; }
    }

    private static readonly char[] PathSeparators = { '/', '\\' };
    private PendingDragState? _pendingDrag;
    private MacRect _lastViewportBounds = MacRect.Empty;
    private MacElement? _outboundOsDragSource;
    private string? _outboundOsDragPreviewLabel;
    private bool _isOutboundOsDragActive;

    internal PointerRouter? AttachedPointerRouter { get; set; }

    internal void BeginOutboundOsDragContext(MacElement source, string? previewLabel)
    {
        _outboundOsDragSource = source;
        _outboundOsDragPreviewLabel = previewLabel;
        _isOutboundOsDragActive = true;
    }

    internal void EndOutboundOsDragContext()
    {
        _outboundOsDragSource = null;
        _outboundOsDragPreviewLabel = null;
        _isOutboundOsDragActive = false;
    }

    /// <summary>
    /// Raised when an active drag session begins.
    /// </summary>
    public event Action? DragStarted;

    /// <summary>
    /// Raised after an active drag session completes with its resulting <see cref="MacDragDropEffects"/>.
    /// </summary>
    public event Action<MacDragDropEffects>? DragCompleted;

    /// <summary>
    /// Raised when an active drag session is cancelled without completing a drop.
    /// </summary>
    public event Action? DragCancelled;

    /// <summary>
    /// Indicates whether a drag session is currently active.
    /// </summary>
    public bool IsDragging { get; private set; }

    /// <summary>
    /// Indicates whether a pointer-threshold pending drag is armed and waiting for pointer movement.
    /// </summary>
    public bool HasPendingDrag => _pendingDrag != null;

    /// <summary>
    /// Indicates whether the current drag session originated from an external OS drag (Win32 OLE / Linux Xdnd).
    /// </summary>
    public bool IsExternalOsDrag { get; private set; }

    /// <summary>
    /// Payload currently being dragged, or <see langword="null"/> when idle.
    /// </summary>
    public MacDataObject? ActiveData { get; private set; }

    /// <summary>
    /// Allowed effects advertised by the drag source for the active drag session.
    /// </summary>
    public MacDragDropEffects ActiveAllowedEffects { get; private set; }

    /// <summary>
    /// Most recent drop effect accepted by <see cref="CurrentTarget"/> (masked by <see cref="ActiveAllowedEffects"/>).
    /// </summary>
    public MacDragDropEffects CurrentEffects { get; private set; }

    /// <summary>
    /// Most recent pointer position in window DIP coordinates during the active drag session.
    /// </summary>
    public MacPoint DragPosition { get; private set; }

    /// <summary>
    /// Drop target currently under <see cref="DragPosition"/>, or <see langword="null"/> when none accepts drops.
    /// </summary>
    public MacElement? CurrentTarget { get; private set; }

    /// <summary>
    /// Optional caption displayed inside the translucent macOS Liquid-Glass drag preview badge.
    /// </summary>
    public string? DragPreviewText { get; private set; }

    /// <summary>
    /// Source element that initiated the active in-app drag, or <see langword="null"/> for external OS drags.
    /// </summary>
    public MacElement? DragSourceElement { get; private set; }

    /// <summary>
    /// Arms a pointer-threshold drag starting at <paramref name="startPos"/>. Once pointer movement exceeds
    /// <paramref name="thresholdDip"/>, <paramref name="dataFactory"/> is invoked and the drag session activates.
    /// </summary>
    public void BeginPendingDrag(
        MacElement source,
        MacPoint startPos,
        Func<MacDataObject> dataFactory,
        MacDragDropEffects allowedEffects = MacDragDropEffects.Copy | MacDragDropEffects.Move,
        string? previewLabel = null,
        float thresholdDip = 5f)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));
        if (dataFactory == null)
            throw new ArgumentNullException(nameof(dataFactory));

        if (IsDragging)
            CancelDrag();

        float safeThreshold = float.IsNaN(thresholdDip) || float.IsInfinity(thresholdDip)
            ? 5f
            : Math.Max(1f, thresholdDip);

        _pendingDrag = new PendingDragState(
            source,
            startPos,
            dataFactory,
            allowedEffects,
            previewLabel,
            safeThreshold);
    }

    /// <summary>
    /// Disarms any pending pointer-threshold drag without affecting active drags.
    /// </summary>
    public void CancelPendingDrag()
    {
        _pendingDrag = null;
    }

    /// <summary>
    /// Checks whether a pending drag has exceeded its distance threshold and promotes it into an active drag.
    /// Returns <see langword="true"/> if promotion occurred.
    /// </summary>
    public bool TryPromotePendingDrag(
        MacElement root,
        MacPoint currentPosition,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        if (!root.Bounds.IsEmpty)
            _lastViewportBounds = root.Bounds;

        PendingDragState? pending = _pendingDrag;
        if (pending == null || IsDragging)
            return false;

        if (!pending.Source.IsEffectivelyEnabled || !IsAttachedToRoot(pending.Source, root))
        {
            _pendingDrag = null;
            return false;
        }

        float dx = currentPosition.X - pending.StartPosition.X;
        float dy = currentPosition.Y - pending.StartPosition.Y;
        float distSq = dx * dx + dy * dy;
        float threshSq = pending.ThresholdDip * pending.ThresholdDip;
        if (distSq < threshSq)
            return false;

        _pendingDrag = null;

        MacDataObject? data = pending.DataFactory();
        if (data == null || data.IsEmpty)
            return false;

        BeginDrag(
            pending.Source,
            data,
            pending.AllowedEffects,
            currentPosition,
            pending.PreviewLabel,
            isExternalOsDrag: false);

        UpdateDrag(root, currentPosition, modifiers);
        return true;
    }

    /// <summary>
    /// Immediately starts an active in-app or OS drag session with the supplied payload.
    /// </summary>
    public void BeginDrag(
        MacElement? source,
        MacDataObject data,
        MacDragDropEffects allowedEffects = MacDragDropEffects.All,
        MacPoint? startPosition = null,
        string? previewLabel = null,
        bool isExternalOsDrag = false)
    {
        if (data == null)
            throw new ArgumentNullException(nameof(data));

        // Same-window OLE / Xdnd re-entry guard:
        // If an outbound OS drag started from this window re-enters while an in-app drag context is active,
        // preserve the originating source element and preview label instead of cancelling and wiping them out.
        if (isExternalOsDrag && source == null && IsDragging && !IsExternalOsDrag)
        {
            _pendingDrag = null;
            IsExternalOsDrag = true;
            ActiveData = data;
            ActiveAllowedEffects = allowedEffects;
            if (startPosition.HasValue)
                DragPosition = startPosition.Value;
            if (!string.IsNullOrWhiteSpace(previewLabel))
                DragPreviewText = ResolvePreviewLabel(previewLabel, data);
            else if (string.IsNullOrWhiteSpace(DragPreviewText))
                DragPreviewText = ResolvePreviewLabel(null, data);
            return;
        }

        MacElement? effectiveSource = source;
        string? effectivePreviewLabel = previewLabel;
        if (isExternalOsDrag && source == null && _isOutboundOsDragActive)
        {
            effectiveSource = _outboundOsDragSource;
            if (string.IsNullOrWhiteSpace(effectivePreviewLabel))
                effectivePreviewLabel = _outboundOsDragPreviewLabel;
        }

        if (IsDragging)
            CancelDrag();

        if (!isExternalOsDrag)
        {
            AttachedPointerRouter?.CancelCaptureInternal(cancelDrag: false);
            if (effectiveSource != null && effectiveSource.IsPressed)
            {
                effectiveSource.IsPressed = false;
                effectiveSource.InvalidateVisual();
            }
        }

        _pendingDrag = null;
        IsDragging = true;
        IsExternalOsDrag = isExternalOsDrag;
        ActiveData = data;
        ActiveAllowedEffects = allowedEffects;
        CurrentEffects = MacDragDropEffects.None;
        DragPosition = startPosition ?? MacPoint.Zero;
        CurrentTarget = null;
        DragSourceElement = effectiveSource;
        DragPreviewText = ResolvePreviewLabel(effectivePreviewLabel, data);

        DragStarted?.Invoke();
    }

    /// <summary>
    /// Advances the active drag session to <paramref name="position"/>, discovering the topmost
    /// accepting <see cref="MacElement.AllowDrop"/> target (bubbling up when inner targets reject the payload)
    /// and dispatching <see cref="MacElement.OnDragLeave"/>, <see cref="MacElement.OnDragEnter"/>, and
    /// <see cref="MacElement.OnDragOver"/> with transform-aware target-local coordinates.
    /// </summary>
    public MacDragDropEffects UpdateDrag(
        MacElement root,
        MacPoint position,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        if (!root.Bounds.IsEmpty)
            _lastViewportBounds = root.Bounds;

        if (!IsDragging || ActiveData == null)
            return MacDragDropEffects.None;

        DragPosition = position;

        MacElement? hit = root.HitTest(position);
        MacElement? oldTarget = CurrentTarget;

        // If the previous target is no longer in the current hit ancestor chain, notify OnDragLeave
        // immediately so sibling target transitions preserve Leave -> Enter ordering.
        if (oldTarget != null && !IsAncestorOrSelf(hit, oldTarget))
        {
            CurrentTarget = null;
            oldTarget.OnDragLeave();
            oldTarget.InvalidateVisual();
            oldTarget = null;

            if (!IsDragging || ActiveData == null)
                return MacDragDropEffects.None;
        }

        MacElement? resolvedTarget = null;
        MacDragDropEffects resolvedEffects = MacDragDropEffects.None;

        MacElement? candidate = FindNextDropTarget(hit);
        while (candidate != null)
        {
            if (!IsDragging || ActiveData == null)
                return MacDragDropEffects.None;

            MacPoint localPos = candidate.PointFromWindow(position);
            bool isExistingTarget = ReferenceEquals(candidate, oldTarget);
            MacDragDropEffects enteredEffect = MacDragDropEffects.None;
            bool enteredHandled = false;

            if (!isExistingTarget)
            {
                var enterArgs = new MacDragEventArgs(
                    localPos,
                    ActiveData,
                    ActiveAllowedEffects,
                    modifiers,
                    DragSourceElement,
                    IsExternalOsDrag);
                candidate.OnDragEnter(enterArgs);
                enteredEffect = enterArgs.Effects;
                enteredHandled = enterArgs.Handled;

                if (!IsDragging || ActiveData == null)
                    return MacDragDropEffects.None;
            }

            var overArgs = new MacDragEventArgs(
                localPos,
                ActiveData,
                ActiveAllowedEffects,
                modifiers,
                DragSourceElement,
                IsExternalOsDrag)
            {
                Effects = enteredEffect,
                Handled = enteredHandled
            };
            candidate.OnDragOver(overArgs);

            if (!IsDragging || ActiveData == null)
                return MacDragDropEffects.None;

            MacDragDropEffects maskedEffects = overArgs.Effects & ActiveAllowedEffects;
            bool rejected = maskedEffects == MacDragDropEffects.None && !overArgs.Handled;
            if (!rejected)
            {
                resolvedTarget = candidate;
                resolvedEffects = maskedEffects;
                break;
            }

            // Inner target rejected the payload: leave it cleanly and continue bubbling to outer AllowDrop ancestors.
            if (isExistingTarget)
            {
                CurrentTarget = null;
                oldTarget = null;
            }

            candidate.OnDragLeave();
            candidate.InvalidateVisual();

            if (!IsDragging || ActiveData == null)
                return MacDragDropEffects.None;

            candidate = FindNextDropTarget(candidate.Parent);
        }

        if (!ReferenceEquals(oldTarget, resolvedTarget))
        {
            CurrentTarget = resolvedTarget;

            if (oldTarget != null)
            {
                oldTarget.OnDragLeave();
                oldTarget.InvalidateVisual();

                if (!IsDragging || ActiveData == null)
                    return MacDragDropEffects.None;
            }

            if (resolvedTarget != null)
            {
                resolvedTarget.InvalidateVisual();
            }
        }

        if (resolvedTarget != null)
        {
            CurrentEffects = resolvedEffects;
        }
        else if (IsExternalOsDrag && ActiveData != null && ActiveData.Files != null && ActiveData.Files.Count > 0)
        {
            // External OS file drops can still be handled by legacy OnFilesDropped / MacWindowRoot.FilesDropped.
            CurrentEffects = (ActiveAllowedEffects & MacDragDropEffects.Copy) != 0
                ? MacDragDropEffects.Copy
                : ActiveAllowedEffects;
        }
        else
        {
            CurrentEffects = MacDragDropEffects.None;
        }

        root.InvalidateVisual();
        return CurrentEffects;
    }

    /// <summary>
    /// Completes the active drag session at <paramref name="position"/>, invoking <see cref="MacElement.OnDrop"/>
    /// on the resolved <see cref="MacElement.AllowDrop"/> target (and falling back to legacy
    /// <see cref="MacElement.OnFilesDropped"/> when <see cref="MacDataObject.Files"/> is present and unhandled).
    /// </summary>
    public MacDragDropEffects CompleteDrop(
        MacElement root,
        MacPoint position,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        if (!root.Bounds.IsEmpty)
            _lastViewportBounds = root.Bounds;

        if (!IsDragging || ActiveData == null)
        {
            _pendingDrag = null;
            return MacDragDropEffects.None;
        }

        // Refresh target and effect right at the release coordinates.
        UpdateDrag(root, position, modifiers);

        if (!IsDragging || ActiveData == null)
            return MacDragDropEffects.None;

        MacDataObject data = ActiveData;
        MacDragDropEffects allowed = ActiveAllowedEffects;
        MacDragDropEffects currentEffect = CurrentEffects;
        MacElement? target = CurrentTarget;
        MacElement? source = DragSourceElement;
        bool isExternal = IsExternalOsDrag;

        // Clear session fields BEFORE invoking drop handlers (re-entrancy safe).
        ClearState();

        MacDragDropEffects finalEffect = MacDragDropEffects.None;
        bool dropHandled = false;

        if (target != null && target.AllowDrop && target.IsEffectivelyEnabled && IsAttachedToRoot(target, root))
        {
            var dropArgs = new MacDragEventArgs(
                target.PointFromWindow(position),
                data,
                allowed,
                modifiers,
                source,
                isExternal)
            {
                Effects = currentEffect
            };

            target.OnDrop(dropArgs);
            target.InvalidateVisual();
            dropHandled = dropArgs.Handled || dropArgs.Effects != MacDragDropEffects.None;
            finalEffect = dropArgs.Effects & allowed;
        }

        if (!dropHandled && data.Files != null && data.Files.Count > 0)
        {
            var fileArgs = new MacFileDropEventArgs(position, data.Files, modifiers);
            if (root is MacWindowRoot windowRoot)
            {
                windowRoot.HandleFilesDropped(fileArgs);
            }
            else
            {
                MacElement? cursor = root.HitTest(position);
                while (cursor != null && !fileArgs.Handled)
                {
                    if (cursor.IsEffectivelyEnabled)
                    {
                        MacFileDropEventArgs localFileArgs = cursor.HasTransformInAncestorChain
                            ? new MacFileDropEventArgs(cursor.PointFromWindow(position), data.Files, modifiers)
                            : fileArgs;
                        cursor.OnFilesDropped(localFileArgs);
                        if (!ReferenceEquals(localFileArgs, fileArgs))
                            fileArgs.Handled = localFileArgs.Handled;
                    }
                    cursor = cursor.Parent;
                }
            }

            if (fileArgs.Handled && finalEffect == MacDragDropEffects.None)
            {
                finalEffect = (allowed & MacDragDropEffects.Copy) != 0
                    ? MacDragDropEffects.Copy
                    : allowed;
            }
        }

        root.InvalidateVisual();
        DragCompleted?.Invoke(finalEffect);
        return finalEffect;
    }

    /// <summary>
    /// Cancels any active or pending drag session, releases any active pointer capture cleanly,
    /// and notifies <see cref="CurrentTarget"/> via <see cref="MacElement.OnDragLeave"/>.
    /// </summary>
    public void CancelDrag()
    {
        _pendingDrag = null;

        if (!IsDragging)
            return;

        MacElement? oldTarget = CurrentTarget;
        MacElement? oldSource = DragSourceElement;
        ClearState();

        if (oldTarget != null)
        {
            oldTarget.OnDragLeave();
            oldTarget.InvalidateVisual();
        }

        AttachedPointerRouter?.CancelCaptureInternal(cancelDrag: false);

        if (oldSource != null && oldSource.IsPressed)
        {
            oldSource.IsPressed = false;
            oldSource.InvalidateVisual();
        }

        DragCancelled?.Invoke();
    }

    /// <summary>
    /// Renders a translucent macOS Liquid-Glass floating drag preview pill with a Copy/Move/Link
    /// effect badge near <see cref="DragPosition"/>, clamped inside the active window viewport,
    /// when a drag session is active.
    /// </summary>
    public void RenderOverlay(IMacCanvas canvas, MacTheme theme)
    {
        RenderOverlay(canvas, theme, MacRect.Empty);
    }

    /// <summary>
    /// Renders a translucent macOS Liquid-Glass floating drag preview pill with a Copy/Move/Link
    /// effect badge near <see cref="DragPosition"/>, clamped inside <paramref name="viewportBounds"/>
    /// (or the active window viewport when empty), when a drag session is active.
    /// </summary>
    public void RenderOverlay(IMacCanvas canvas, MacTheme theme, MacRect viewportBounds)
    {
        if (!IsDragging || canvas == null || theme == null)
            return;

        // External OS drags normally render a native shell drag image; still show a clean Liquid-Glass badge
        // whenever a target actively accepts the drop or a custom preview caption was supplied.
        if (IsExternalOsDrag && CurrentEffects == MacDragDropEffects.None && string.IsNullOrWhiteSpace(DragPreviewText))
            return;

        string label = !string.IsNullOrWhiteSpace(DragPreviewText) ? DragPreviewText! : "Item";

        MacTextStyle textStyle = theme.Typography.GetStyle(
            MacTypographyRole.Subheadline,
            theme.LabelColor,
            MacTextAlignment.Start) with
        {
            FontSize = 12f,
            Weight = MacFontWeight.Medium,
            VerticalAlignment = MacUI.Sharp.Primitives.MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        MacSize measured = canvas.MeasureText(label, textStyle, maxWidth: 220f);
        float textW = MathHelper.Clamp(measured.Width, 24f, 220f);

        const float badgeDiameter = 16f;
        const float padLeft = 8f;
        const float badgeGap = 7f;
        const float padRight = 11f;
        const float pillHeight = 28f;

        float pillW = padLeft + badgeDiameter + badgeGap + textW + padRight;
        float pillX = DragPosition.X + 14f;
        float pillY = DragPosition.Y + 14f;

        MacRect viewport = ResolveOverlayViewport(viewportBounds);
        if (!viewport.IsEmpty)
        {
            const float edgeMargin = 6f;
            float minX = viewport.Left + edgeMargin;
            float maxX = viewport.Right - edgeMargin - pillW;
            if (maxX < minX)
            {
                minX = viewport.Left;
                maxX = Math.Max(viewport.Left, viewport.Right - pillW);
            }

            float minY = viewport.Top + edgeMargin;
            float maxY = viewport.Bottom - edgeMargin - pillHeight;
            if (maxY < minY)
            {
                minY = viewport.Top;
                maxY = Math.Max(viewport.Top, viewport.Bottom - pillHeight);
            }

            if (pillX > maxX)
            {
                float flippedX = DragPosition.X - 14f - pillW;
                pillX = flippedX >= minX ? flippedX : maxX;
            }

            if (pillY > maxY)
            {
                float flippedY = DragPosition.Y - 14f - pillHeight;
                pillY = flippedY >= minY ? flippedY : maxY;
            }

            pillX = MathHelper.Clamp(pillX, minX, maxX);
            pillY = MathHelper.Clamp(pillY, minY, maxY);
        }

        MacRect pillRect = new(pillX, pillY, pillW, pillHeight);
        MacCornerRadius corner = new(pillHeight * 0.5f);

        canvas.Save();
        try
        {
            canvas.DrawShadow(pillRect, corner, theme.PopupShadow, squircle: true);

            if (theme.IsLiquidGlass)
            {
                canvas.DrawBackdropBlur(pillRect, corner, theme.OverlayGlass, squircle: true);
            }

            MacColor pillFill = theme.IsDark
                ? MacColor.FromRgba(38, 42, 52, theme.IsLiquidGlass ? 0.80 : 0.92)
                : MacColor.FromRgba(255, 255, 255, theme.IsLiquidGlass ? 0.84 : 0.94);

            MacColor pillBorder = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, theme.IsLiquidGlass ? 0.28 : 0.16)
                : MacColor.FromRgba(0, 0, 0, theme.IsLiquidGlass ? 0.12 : 0.14);

            canvas.DrawRoundRect(
                pillRect,
                corner,
                new MacSolidBrush(pillFill),
                stroke: pillBorder,
                strokeWidth: 1f,
                squircle: true);

            if (theme.IsLiquidGlass)
            {
                MacColor glint = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.22)
                    : MacColor.FromRgba(255, 255, 255, 0.90);
                canvas.DrawLine(
                    new MacPoint(pillRect.Left + 12f, pillRect.Top + 1f),
                    new MacPoint(pillRect.Right - 12f, pillRect.Top + 1f),
                    glint,
                    1f,
                    roundCap: true);
            }

            MacRect badgeRect = new(
                pillRect.X + padLeft,
                pillRect.Y + (pillHeight - badgeDiameter) * 0.5f,
                badgeDiameter,
                badgeDiameter);

            DrawEffectBadge(canvas, badgeRect, CurrentEffects, theme);

            MacRect textRect = new(
                badgeRect.Right + badgeGap,
                pillRect.Y,
                Math.Max(0f, pillRect.Right - (badgeRect.Right + badgeGap) - padRight + 2f),
                pillHeight);
            canvas.DrawText(label, textRect, textStyle);
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void ClearState()
    {
        _pendingDrag = null;
        IsDragging = false;
        IsExternalOsDrag = false;
        ActiveData = null;
        ActiveAllowedEffects = MacDragDropEffects.None;
        CurrentEffects = MacDragDropEffects.None;
        CurrentTarget = null;
        DragPreviewText = null;
        DragSourceElement = null;
    }

    private static void DrawEffectBadge(
        IMacCanvas canvas,
        MacRect badgeRect,
        MacDragDropEffects effect,
        MacTheme theme)
    {
        float cx = badgeRect.CenterX;
        float cy = badgeRect.CenterY;

        if ((effect & MacDragDropEffects.Copy) != 0)
        {
            MacColor fill = MacSystemColors.SystemGreen.Resolve(theme.IsDark);
            canvas.DrawEllipse(badgeRect, new MacSolidBrush(fill));
            canvas.DrawLine(new MacPoint(cx - 3.5f, cy), new MacPoint(cx + 3.5f, cy), MacColor.White, 1.6f, roundCap: true);
            canvas.DrawLine(new MacPoint(cx, cy - 3.5f), new MacPoint(cx, cy + 3.5f), MacColor.White, 1.6f, roundCap: true);
        }
        else if ((effect & MacDragDropEffects.Link) != 0)
        {
            MacColor fill = MacSystemColors.SystemIndigo.Resolve(theme.IsDark);
            canvas.DrawEllipse(badgeRect, new MacSolidBrush(fill));
            // Curved link arrow glyph
            canvas.DrawLine(new MacPoint(cx - 3.2f, cy + 2.6f), new MacPoint(cx + 3.0f, cy - 2.6f), MacColor.White, 1.5f, roundCap: true);
            canvas.DrawLine(new MacPoint(cx - 0.5f, cy - 2.6f), new MacPoint(cx + 3.0f, cy - 2.6f), MacColor.White, 1.5f, roundCap: true);
            canvas.DrawLine(new MacPoint(cx + 3.0f, cy - 2.6f), new MacPoint(cx + 3.0f, cy + 0.9f), MacColor.White, 1.5f, roundCap: true);
        }
        else if ((effect & MacDragDropEffects.Move) != 0)
        {
            MacColor fill = theme.AccentColor;
            canvas.DrawEllipse(badgeRect, new MacSolidBrush(fill));
            // Clean right-pointing move arrow
            canvas.DrawLine(new MacPoint(cx - 3.5f, cy), new MacPoint(cx + 3.2f, cy), MacColor.White, 1.5f, roundCap: true);
            canvas.DrawLine(new MacPoint(cx + 0.5f, cy - 2.8f), new MacPoint(cx + 3.2f, cy), MacColor.White, 1.5f, roundCap: true);
            canvas.DrawLine(new MacPoint(cx + 0.5f, cy + 2.8f), new MacPoint(cx + 3.2f, cy), MacColor.White, 1.5f, roundCap: true);
        }
        else
        {
            MacColor fill = theme.IsDark
                ? MacColor.FromRgba(150, 154, 164, 0.45)
                : MacColor.FromRgba(120, 124, 134, 0.42);
            canvas.DrawEllipse(badgeRect, new MacSolidBrush(fill));
            canvas.DrawLine(new MacPoint(cx - 3.0f, cy - 3.0f), new MacPoint(cx + 3.0f, cy + 3.0f), MacColor.White, 1.5f, roundCap: true);
        }
    }

    private MacRect ResolveOverlayViewport(MacRect explicitViewport)
    {
        if (!explicitViewport.IsEmpty)
            return explicitViewport;

        MacRect? activeClip = MacRenderCullContext.ActiveClipRect;
        if (activeClip.HasValue && !activeClip.Value.IsEmpty && !MacRenderCullContext.IsPartialDirtyClip)
            return activeClip.Value;

        if (!_lastViewportBounds.IsEmpty)
            return _lastViewportBounds;

        MacElement? anchor = CurrentTarget ?? DragSourceElement;
        if (anchor != null)
        {
            MacElement root = anchor;
            while (root.Parent != null)
                root = root.Parent;
            if (!root.Bounds.IsEmpty)
                return root.Bounds;
        }

        return MacRect.Empty;
    }

    private static MacElement? FindNextDropTarget(MacElement? start)
    {
        MacElement? current = start;
        while (current != null)
        {
            if (current.AllowDrop && current.IsEffectivelyEnabled)
                return current;
            current = current.Parent;
        }

        return null;
    }

    private static bool IsAncestorOrSelf(MacElement? descendant, MacElement ancestor)
    {
        MacElement? current = descendant;
        while (current != null)
        {
            if (ReferenceEquals(current, ancestor))
                return true;
            current = current.Parent;
        }

        return false;
    }

    private static string? ResolvePreviewLabel(string? explicitLabel, MacDataObject data)
    {
        if (!string.IsNullOrWhiteSpace(explicitLabel))
            return explicitLabel!.Trim();

        if (data.Files != null && data.Files.Count > 0)
        {
            if (data.Files.Count == 1)
            {
                string single = data.Files[0].TrimEnd(PathSeparators);
                int sep = single.LastIndexOfAny(PathSeparators);
                string fileName = sep >= 0 && sep + 1 < single.Length
                    ? single.Substring(sep + 1)
                    : single;
                return string.IsNullOrEmpty(fileName) ? data.Files[0] : fileName;
            }

            return data.Files.Count + " items";
        }

        if (!string.IsNullOrWhiteSpace(data.Text))
        {
            string trimmed = data.Text!.Trim();
            int nl = trimmed.IndexOf('\n');
            if (nl >= 0)
                trimmed = trimmed.Substring(0, nl).Trim();
            if (trimmed.Length > 36)
                trimmed = trimmed.Substring(0, 35) + "\u2026";
            return trimmed;
        }

        if (data.Image != null)
            return "Image";

        return null;
    }

    private static bool IsAttachedToRoot(MacElement element, MacElement root)
    {
        MacElement? current = element;
        while (current != null)
        {
            if (ReferenceEquals(current, root))
                return true;
            current = current.Parent;
        }

        return false;
    }
}

/// <summary>
/// Static drag-and-drop initiation facade bridging controls to their owning
/// <see cref="MacWindowRoot.DragDropManager"/> and optional native <see cref="IOsDragDropCapability"/>.
/// </summary>
public static class MacDragDrop
{
    /// <summary>
    /// Initiates a drag-and-drop operation originating from <paramref name="source"/> with the specified
    /// <paramref name="data"/> payload and <paramref name="allowedEffects"/>.
    /// Set <paramref name="useOsDrag"/> to <see langword="true"/> to delegate outbound cross-process dragging
    /// directly to <see cref="IOsDragDropCapability.StartOsDrag"/> when supported by the attached native window.
    /// </summary>
    public static MacDragDropEffects DoDragDrop(
        MacElement source,
        MacDataObject data,
        MacDragDropEffects allowedEffects = MacDragDropEffects.Copy | MacDragDropEffects.Move,
        string? previewLabel = null,
        bool useOsDrag = false)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));
        if (data == null)
            throw new ArgumentNullException(nameof(data));

        MacWindowRoot? root = MacWindowRoot.FindFor(source);
        if (root == null)
            return MacDragDropEffects.None;

        if (useOsDrag && root.AttachedWindow is IOsDragDropCapability osDrag)
        {
            root.PointerRouter.CancelCapture();
            root.DragDropManager.BeginOutboundOsDragContext(source, previewLabel);
            try
            {
                return osDrag.StartOsDrag(data, allowedEffects);
            }
            finally
            {
                root.DragDropManager.EndOutboundOsDragContext();
            }
        }

        MacPoint startPos = root.PointerRouter.LastPointerPosition;
        root.PointerRouter.CancelCapture();
        root.DragDropManager.BeginDrag(
            source,
            data,
            allowedEffects,
            startPos,
            previewLabel,
            isExternalOsDrag: false);

        MacDragDropEffects effect = root.DragDropManager.UpdateDrag(root, startPos, MacKeyModifiers.None);
        root.InvalidateVisual();
        return effect;
    }

    /// <summary>
    /// Arms a pointer-threshold drag session on the owning <see cref="MacWindowRoot.DragDropManager"/>.
    /// </summary>
    public static void BeginPendingDrag(
        MacElement source,
        MacPoint startPosition,
        Func<MacDataObject> dataFactory,
        MacDragDropEffects allowedEffects = MacDragDropEffects.Copy | MacDragDropEffects.Move,
        string? previewLabel = null,
        float thresholdDip = 5f)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));
        if (dataFactory == null)
            throw new ArgumentNullException(nameof(dataFactory));

        MacWindowRoot? root = MacWindowRoot.FindFor(source);
        root?.DragDropManager.BeginPendingDrag(
            source,
            startPosition,
            dataFactory,
            allowedEffects,
            previewLabel,
            thresholdDip);
    }

    /// <summary>
    /// Cancels any active or pending drag session on the <see cref="MacWindowRoot"/> owning <paramref name="element"/>.
    /// </summary>
    public static void CancelDrag(MacElement? element)
    {
        MacWindowRoot? root = element != null ? MacWindowRoot.FindFor(element) : null;
        root?.DragDropManager.CancelDrag();
    }
}

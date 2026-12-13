using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Overlay;

/// <summary>
/// Computes viewport-safe popup bounds with automatic vertical/horizontal flipping
/// and margin-aware edge clamping for menus, popovers, dropdowns, and tooltips.
/// </summary>
public static class PopupPositioner
{
    /// <summary>
    /// Calculates the final rectangle for a popup of size <paramref name="popupSize"/> anchored to
    /// <paramref name="anchor"/> within <paramref name="viewport"/>.
    /// Automatically flips placement across the primary axis when overflowing the viewport,
    /// then clamps cleanly within <c>[viewport + margin]</c>.
    /// </summary>
    public static MacRect CalculateBounds(
        MacRect anchor,
        MacSize popupSize,
        MacRect viewport,
        MacPopupPlacement placement = MacPopupPlacement.BottomStart,
        float offset = 6f,
        float margin = 8f)
    {
        return CalculateBounds(anchor, popupSize, viewport, placement, offset, margin, out _);
    }

    /// <summary>
    /// Calculates the final rectangle for a popup and outputs the <paramref name="resolvedPlacement"/>
    /// after any automatic edge flipping.
    /// </summary>
    public static MacRect CalculateBounds(
        MacRect anchor,
        MacSize popupSize,
        MacRect viewport,
        MacPopupPlacement placement,
        float offset,
        float margin,
        out MacPopupPlacement resolvedPlacement)
    {
        float popupW = float.IsNaN(popupSize.Width) || float.IsInfinity(popupSize.Width)
            ? 0f
            : Math.Max(0f, popupSize.Width);
        float popupH = float.IsNaN(popupSize.Height) || float.IsInfinity(popupSize.Height)
            ? 0f
            : Math.Max(0f, popupSize.Height);

        if (viewport.IsEmpty)
        {
            resolvedPlacement = placement;
            MacPoint raw = ComputeRawOrigin(anchor, popupW, popupH, viewport, placement, offset);
            return new MacRect(raw.X, raw.Y, popupW, popupH);
        }

        float safeMargin = Math.Max(0f, margin);
        float usableW = viewport.Width - safeMargin * 2f;
        float usableH = viewport.Height - safeMargin * 2f;

        float minX = usableW > 0f ? viewport.Left + safeMargin : viewport.Left;
        float maxX = usableW > 0f ? viewport.Right - safeMargin : viewport.Right;
        float minY = usableH > 0f ? viewport.Top + safeMargin : viewport.Top;
        float maxY = usableH > 0f ? viewport.Bottom - safeMargin : viewport.Bottom;

        float maxAllowedW = Math.Max(0f, maxX - minX);
        float maxAllowedH = Math.Max(0f, maxY - minY);

        if (popupW > maxAllowedW)
            popupW = maxAllowedW;
        if (popupH > maxAllowedH)
            popupH = maxAllowedH;

        resolvedPlacement = ResolveFlippedPlacement(anchor, popupW, popupH, minX, maxX, minY, maxY, placement, offset);
        MacPoint origin = ComputeRawOrigin(anchor, popupW, popupH, viewport, resolvedPlacement, offset);

        float clampedX = MathHelper.Clamp(origin.X, minX, Math.Max(minX, maxX - popupW));
        float clampedY = MathHelper.Clamp(origin.Y, minY, Math.Max(minY, maxY - popupH));

        return new MacRect(clampedX, clampedY, popupW, popupH);
    }

    private static MacPopupPlacement ResolveFlippedPlacement(
        MacRect anchor,
        float popupW,
        float popupH,
        float minX,
        float maxX,
        float minY,
        float maxY,
        MacPopupPlacement placement,
        float offset)
    {
        switch (placement)
        {
            case MacPopupPlacement.BottomStart:
            case MacPopupPlacement.BottomCenter:
            case MacPopupPlacement.BottomEnd:
            {
                float belowY = anchor.Bottom + offset;
                if (belowY + popupH > maxY)
                {
                    float aboveY = anchor.Top - offset - popupH;
                    float spaceBelow = maxY - belowY;
                    float spaceAbove = (anchor.Top - offset) - minY;
                    if (aboveY >= minY || spaceAbove > spaceBelow)
                        return FlipVertical(placement);
                }
                return placement;
            }

            case MacPopupPlacement.TopStart:
            case MacPopupPlacement.TopCenter:
            case MacPopupPlacement.TopEnd:
            {
                float aboveY = anchor.Top - offset - popupH;
                if (aboveY < minY)
                {
                    float belowY = anchor.Bottom + offset;
                    float spaceAbove = (anchor.Top - offset) - minY;
                    float spaceBelow = maxY - belowY;
                    if (belowY + popupH <= maxY || spaceBelow > spaceAbove)
                        return FlipVertical(placement);
                }
                return placement;
            }

            case MacPopupPlacement.RightStart:
            {
                float rightX = anchor.Right + offset;
                if (rightX + popupW > maxX)
                {
                    float leftX = anchor.Left - offset - popupW;
                    float spaceRight = maxX - rightX;
                    float spaceLeft = (anchor.Left - offset) - minX;
                    if (leftX >= minX || spaceLeft > spaceRight)
                        return MacPopupPlacement.LeftStart;
                }
                return placement;
            }

            case MacPopupPlacement.LeftStart:
            {
                float leftX = anchor.Left - offset - popupW;
                if (leftX < minX)
                {
                    float rightX = anchor.Right + offset;
                    float spaceLeft = (anchor.Left - offset) - minX;
                    float spaceRight = maxX - rightX;
                    if (rightX + popupW <= maxX || spaceRight > spaceLeft)
                        return MacPopupPlacement.RightStart;
                }
                return placement;
            }

            case MacPopupPlacement.Center:
            default:
                return placement;
        }
    }

    private static MacPopupPlacement FlipVertical(MacPopupPlacement placement) =>
        placement switch
        {
            MacPopupPlacement.BottomStart => MacPopupPlacement.TopStart,
            MacPopupPlacement.BottomCenter => MacPopupPlacement.TopCenter,
            MacPopupPlacement.BottomEnd => MacPopupPlacement.TopEnd,
            MacPopupPlacement.TopStart => MacPopupPlacement.BottomStart,
            MacPopupPlacement.TopCenter => MacPopupPlacement.BottomCenter,
            MacPopupPlacement.TopEnd => MacPopupPlacement.BottomEnd,
            _ => placement
        };

    private static MacPoint ComputeRawOrigin(
        MacRect anchor,
        float popupW,
        float popupH,
        MacRect viewport,
        MacPopupPlacement placement,
        float offset)
    {
        switch (placement)
        {
            case MacPopupPlacement.BottomStart:
                return new MacPoint(anchor.Left, anchor.Bottom + offset);

            case MacPopupPlacement.BottomCenter:
                return new MacPoint(anchor.CenterX - popupW * 0.5f, anchor.Bottom + offset);

            case MacPopupPlacement.BottomEnd:
                return new MacPoint(anchor.Right - popupW, anchor.Bottom + offset);

            case MacPopupPlacement.TopStart:
                return new MacPoint(anchor.Left, anchor.Top - offset - popupH);

            case MacPopupPlacement.TopCenter:
                return new MacPoint(anchor.CenterX - popupW * 0.5f, anchor.Top - offset - popupH);

            case MacPopupPlacement.TopEnd:
                return new MacPoint(anchor.Right - popupW, anchor.Top - offset - popupH);

            case MacPopupPlacement.RightStart:
                return new MacPoint(anchor.Right + offset, anchor.Top);

            case MacPopupPlacement.LeftStart:
                return new MacPoint(anchor.Left - offset - popupW, anchor.Top);

            case MacPopupPlacement.Center:
            {
                MacRect target = anchor.IsEmpty && !viewport.IsEmpty ? viewport : anchor;
                return new MacPoint(target.CenterX - popupW * 0.5f, target.CenterY - popupH * 0.5f);
            }

            default:
                return new MacPoint(anchor.Left, anchor.Bottom + offset);
        }
    }
}

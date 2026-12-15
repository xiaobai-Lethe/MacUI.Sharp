using System.ComponentModel;
using System.Globalization;
using System.Text;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Low-level pure-C# Wayland wire-protocol utilities covering fractional scaling (<c>wp_fractional_scale_v1</c>),
/// <c>wl_fixed_t</c> 24.8 fixed-point conversion, high-resolution pointer wheel normalization
/// (<c>wl_pointer</c> v8 <c>axis_value120</c>), cursor shape mapping (<c>wp_cursor_shape_device_v1</c>
/// and Xcursor fallback chains), RFC 2483/8089 <c>text/uri-list</c> drag-and-drop/clipboard codecs,
/// UTF-16/UTF-8 byte-offset translation for <c>zwp_text_input_v3</c> IME events,
/// <c>xdg_positioner</c> constants and popup clamping, and XDG Desktop Portal <c>parent_window</c>
/// handle formatting. Intended for internal Linux platform backend and advanced interop use;
/// compatible with .NET Framework 4.8 and .NET 8-11 (including NativeAOT).
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class WaylandProtocolExtensions
{
    private const uint FractionalScaleDenominator = 120u;
    private const float MinFractionalScale = 0.5f;
    private const float MaxFractionalScale = 8.0f;
    private const float WlFixedScale = 256f;
    private const double WlFixedScaleDouble = 256.0;
    private const float AxisValue120Unit = 120f;
    private const float DefaultPixelsPerNotch = 15f;

    private static readonly char[] LineSeparators = { '\r', '\n' };
    private static readonly char[] UpperHexDigits =
    {
        '0', '1', '2', '3', '4', '5', '6', '7',
        '8', '9', 'A', 'B', 'C', 'D', 'E', 'F'
    };

    // wp_cursor_shape_device_v1::shape (wayland-protocols/staging/cursor-shape/cursor-shape-v1.xml)
    /// <summary><c>wp_cursor_shape_device_v1::shape::default</c> (<c>1</c>).</summary>
    public const uint WpCursorShapeDefault = 1u;

    /// <summary><c>wp_cursor_shape_device_v1::shape::pointer</c> (<c>4</c>).</summary>
    public const uint WpCursorShapePointer = 4u;

    /// <summary><c>wp_cursor_shape_device_v1::shape::text</c> (<c>9</c>).</summary>
    public const uint WpCursorShapeText = 9u;

    /// <summary><c>wp_cursor_shape_device_v1::shape::ew_resize</c> (<c>26</c>).</summary>
    public const uint WpCursorShapeEwResize = 26u;

    /// <summary><c>wp_cursor_shape_device_v1::shape::ns_resize</c> (<c>27</c>).</summary>
    public const uint WpCursorShapeNsResize = 27u;

    /// <summary><c>wp_cursor_shape_device_v1::shape::nesw_resize</c> (<c>28</c>).</summary>
    public const uint WpCursorShapeNeswResize = 28u;

    /// <summary><c>wp_cursor_shape_device_v1::shape::nwse_resize</c> (<c>29</c>).</summary>
    public const uint WpCursorShapeNwseResize = 29u;

    // xdg_positioner::anchor (stable xdg-shell.xml)
    /// <summary><c>xdg_positioner::anchor::none</c> (<c>0</c>).</summary>
    public const uint XdgAnchorNone = 0u;

    /// <summary><c>xdg_positioner::anchor::top</c> (<c>1</c>).</summary>
    public const uint XdgAnchorTop = 1u;

    /// <summary><c>xdg_positioner::anchor::bottom</c> (<c>2</c>).</summary>
    public const uint XdgAnchorBottom = 2u;

    /// <summary><c>xdg_positioner::anchor::left</c> (<c>3</c>).</summary>
    public const uint XdgAnchorLeft = 3u;

    /// <summary><c>xdg_positioner::anchor::right</c> (<c>4</c>).</summary>
    public const uint XdgAnchorRight = 4u;

    /// <summary><c>xdg_positioner::anchor::top_left</c> (<c>5</c>).</summary>
    public const uint XdgAnchorTopLeft = 5u;

    /// <summary><c>xdg_positioner::anchor::bottom_left</c> (<c>6</c>).</summary>
    public const uint XdgAnchorBottomLeft = 6u;

    /// <summary><c>xdg_positioner::anchor::top_right</c> (<c>7</c>).</summary>
    public const uint XdgAnchorTopRight = 7u;

    /// <summary><c>xdg_positioner::anchor::bottom_right</c> (<c>8</c>).</summary>
    public const uint XdgAnchorBottomRight = 8u;

    // xdg_positioner::gravity (stable xdg-shell.xml)
    /// <summary><c>xdg_positioner::gravity::none</c> (<c>0</c>).</summary>
    public const uint XdgGravityNone = 0u;

    /// <summary><c>xdg_positioner::gravity::top</c> (<c>1</c>).</summary>
    public const uint XdgGravityTop = 1u;

    /// <summary><c>xdg_positioner::gravity::bottom</c> (<c>2</c>).</summary>
    public const uint XdgGravityBottom = 2u;

    /// <summary><c>xdg_positioner::gravity::left</c> (<c>3</c>).</summary>
    public const uint XdgGravityLeft = 3u;

    /// <summary><c>xdg_positioner::gravity::right</c> (<c>4</c>).</summary>
    public const uint XdgGravityRight = 4u;

    /// <summary><c>xdg_positioner::gravity::top_left</c> (<c>5</c>).</summary>
    public const uint XdgGravityTopLeft = 5u;

    /// <summary><c>xdg_positioner::gravity::bottom_left</c> (<c>6</c>).</summary>
    public const uint XdgGravityBottomLeft = 6u;

    /// <summary><c>xdg_positioner::gravity::top_right</c> (<c>7</c>).</summary>
    public const uint XdgGravityTopRight = 7u;

    /// <summary><c>xdg_positioner::gravity::bottom_right</c> (<c>8</c>).</summary>
    public const uint XdgGravityBottomRight = 8u;

    // xdg_positioner::constraint_adjustment bitfield (stable xdg-shell.xml)
    /// <summary><c>xdg_positioner::constraint_adjustment::none</c> (<c>0</c>).</summary>
    public const uint XdgConstraintNone = 0u;

    /// <summary><c>xdg_positioner::constraint_adjustment::slide_x</c> (<c>1</c>).</summary>
    public const uint XdgConstraintSlideX = 1u;

    /// <summary><c>xdg_positioner::constraint_adjustment::slide_y</c> (<c>2</c>).</summary>
    public const uint XdgConstraintSlideY = 2u;

    /// <summary><c>xdg_positioner::constraint_adjustment::flip_x</c> (<c>4</c>).</summary>
    public const uint XdgConstraintFlipX = 4u;

    /// <summary><c>xdg_positioner::constraint_adjustment::flip_y</c> (<c>8</c>).</summary>
    public const uint XdgConstraintFlipY = 8u;

    /// <summary><c>xdg_positioner::constraint_adjustment::resize_x</c> (<c>16</c>).</summary>
    public const uint XdgConstraintResizeX = 16u;

    /// <summary><c>xdg_positioner::constraint_adjustment::resize_y</c> (<c>32</c>).</summary>
    public const uint XdgConstraintResizeY = 32u;

    /// <summary>
    /// All <c>xdg_positioner::constraint_adjustment</c> flags combined
    /// (<c>slide_x | slide_y | flip_x | flip_y | resize_x | resize_y</c> = <c>63</c>).
    /// </summary>
    public const uint XdgConstraintDefault =
        XdgConstraintSlideX |
        XdgConstraintSlideY |
        XdgConstraintFlipX |
        XdgConstraintFlipY |
        XdgConstraintResizeX |
        XdgConstraintResizeY;

    // Pre-allocated read-only Xcursor fallback lists (zero per-call allocation)
    private static readonly IReadOnlyList<string> ArrowCursorNames =
        Array.AsReadOnly(new[] { "default", "left_ptr", "arrow" });

    private static readonly IReadOnlyList<string> HandCursorNames =
        Array.AsReadOnly(new[] { "pointer", "hand2", "hand1", "left_ptr" });

    private static readonly IReadOnlyList<string> IBeamCursorNames =
        Array.AsReadOnly(new[] { "text", "xterm", "ibeam", "left_ptr" });

    private static readonly IReadOnlyList<string> ResizeHorizontalCursorNames =
        Array.AsReadOnly(new[] { "ew-resize", "sb_h_double_arrow", "h_double_arrow", "col-resize", "left_ptr" });

    private static readonly IReadOnlyList<string> ResizeVerticalCursorNames =
        Array.AsReadOnly(new[] { "ns-resize", "sb_v_double_arrow", "v_double_arrow", "row-resize", "left_ptr" });

    private static readonly IReadOnlyList<string> ResizeNwSeCursorNames =
        Array.AsReadOnly(new[] { "nwse-resize", "bd_double_arrow", "size_fdiag", "top_left_corner", "left_ptr" });

    private static readonly IReadOnlyList<string> ResizeNeSwCursorNames =
        Array.AsReadOnly(new[] { "nesw-resize", "fd_double_arrow", "size_bdiag", "top_right_corner", "left_ptr" });

    /// <summary>
    /// Converts a <c>wp_fractional_scale_v1::preferred_scale</c> 1/120th fixed-denominator value
    /// to a floating-point scale factor clamped to <c>[0.5, 8.0]</c>, defaulting to <c>1.0</c>
    /// when <paramref name="scale120"/> is <c>0</c>.
    /// </summary>
    public static float FractionalScaleToFloat(uint scale120)
    {
        if (scale120 == 0u)
            return 1f;

        float scale = scale120 / (float)FractionalScaleDenominator;
        return MathHelper.Clamp(scale, MinFractionalScale, MaxFractionalScale);
    }

    /// <summary>
    /// Computes the physical pixel dimension for a logical Wayland surface dimension and
    /// fractional scale factor, rounding midpoints away from zero and guaranteeing at least <c>1</c> pixel.
    /// </summary>
    public static int ComputePhysicalDimension(int logicalDimension, float scale)
    {
        int safeLogical = Math.Max(1, logicalDimension);
        float clampedScale = !IsFinite(scale) || scale <= 0f
            ? 1f
            : MathHelper.Clamp(scale, MinFractionalScale, MaxFractionalScale);

        double rounded = Math.Round(safeLogical * clampedScale, MidpointRounding.AwayFromZero);
        if (rounded >= int.MaxValue)
            return int.MaxValue;

        return Math.Max(1, (int)rounded);
    }

    /// <summary>
    /// Converts a Wayland 24.8 signed fixed-point value (<c>wl_fixed_t</c>) to a single-precision float.
    /// </summary>
    public static float WlFixedToFloat(int wlFixed) => wlFixed / WlFixedScale;

    /// <summary>
    /// Converts a single-precision float to a Wayland 24.8 signed fixed-point value (<c>wl_fixed_t</c>).
    /// </summary>
    public static int FloatToWlFixed(float value)
    {
        if (float.IsNaN(value))
            return 0;
        if (float.IsPositiveInfinity(value))
            return int.MaxValue;
        if (float.IsNegativeInfinity(value))
            return int.MinValue;

        double scaled = Math.Round(value * WlFixedScaleDouble);
        if (scaled >= int.MaxValue)
            return int.MaxValue;
        if (scaled <= int.MinValue)
            return int.MinValue;

        return (int)scaled;
    }

    /// <summary>
    /// Normalizes a <c>wl_pointer</c> v8 <c>axis_value120</c> high-resolution scroll delta
    /// into fractional wheel notches (<c>value120 / 120f</c>), preserving Wayland axis sign
    /// (negative = up/left, positive = down/right).
    /// </summary>
    public static float NormalizeAxisValue120(int value120) => value120 / AxisValue120Unit;

    /// <summary>
    /// Normalizes a continuous <c>wl_pointer::axis</c> pixel scroll delta into smooth wheel notches
    /// using <paramref name="pixelsPerNotch"/> (defaulting to <c>15.0</c> logical pixels per notch),
    /// preserving Wayland axis sign.
    /// </summary>
    public static float NormalizeAxisContinuous(float wlFixedPixels, float pixelsPerNotch = DefaultPixelsPerNotch)
    {
        if (!IsFinite(wlFixedPixels))
            return 0f;

        float safePixelsPerNotch = IsFinite(pixelsPerNotch) && pixelsPerNotch > 0f
            ? pixelsPerNotch
            : DefaultPixelsPerNotch;

        return wlFixedPixels / safePixelsPerNotch;
    }

    /// <summary>
    /// Maps a <see cref="MacCursorType"/> to the exact <c>wp_cursor_shape_device_v1::shape</c>
    /// protocol enum value defined in <c>cursor-shape-v1.xml</c>.
    /// </summary>
    public static uint MapCursorToWpCursorShape(MacCursorType cursor) => cursor switch
    {
        MacCursorType.Hand => WpCursorShapePointer,
        MacCursorType.IBeam => WpCursorShapeText,
        MacCursorType.ResizeHorizontal => WpCursorShapeEwResize,
        MacCursorType.ResizeVertical => WpCursorShapeNsResize,
        MacCursorType.ResizeNwSe => WpCursorShapeNwseResize,
        MacCursorType.ResizeNeSw => WpCursorShapeNeswResize,
        _ => WpCursorShapeDefault
    };

    /// <summary>
    /// Maps a <see cref="MacCursorType"/> to an ordered Xcursor / <c>libwayland-cursor</c>
    /// theme name fallback list ending with <c>left_ptr</c> / <c>arrow</c>.
    /// </summary>
    public static IReadOnlyList<string> MapCursorToXCursorNames(MacCursorType cursor) => cursor switch
    {
        MacCursorType.Hand => HandCursorNames,
        MacCursorType.IBeam => IBeamCursorNames,
        MacCursorType.ResizeHorizontal => ResizeHorizontalCursorNames,
        MacCursorType.ResizeVertical => ResizeVerticalCursorNames,
        MacCursorType.ResizeNwSe => ResizeNwSeCursorNames,
        MacCursorType.ResizeNeSw => ResizeNeSwCursorNames,
        _ => ArrowCursorNames
    };

    /// <summary>
    /// Parses an RFC 2483 / RFC 8089 <c>text/uri-list</c> payload from Wayland drag-and-drop or clipboard
    /// transfers into deduplicated local filesystem paths, preserving first-seen order.
    /// Ignores empty lines, <c>#</c> comment lines, and non-local or non-<c>file:</c> URIs,
    /// and properly percent-decodes UTF-8 byte sequences (including spaces and CJK characters).
    /// </summary>
    public static IReadOnlyList<string> ParseUriListToLocalPaths(string? uriList)
    {
        if (uriList is null || string.IsNullOrWhiteSpace(uriList))
            return Array.Empty<string>();

        string[] lines = uriList.Split(LineSeparators, StringSplitOptions.RemoveEmptyEntries);
        var results = new List<string>(lines.Length);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim().TrimEnd('\0').Trim();
            if (line.Length == 0 || line[0] == '#')
                continue;

            string? localPath = TryParseSingleFileUriToLocalPath(line);
            if (localPath is not null && localPath.Length > 0 && seen.Add(localPath))
                results.Add(localPath);
        }

        return results.Count == 0 ? Array.Empty<string>() : results;
    }

    /// <summary>
    /// Formats absolute local filesystem paths as an RFC 2483 <c>text/uri-list</c> payload
    /// (<c>file://...</c> lines terminated with <c>\r\n</c>) with RFC 3986 UTF-8 percent-encoding.
    /// Ignores null, whitespace, or non-absolute entries and deduplicates preserving order.
    /// </summary>
    public static string FormatLocalPathsAsUriList(IReadOnlyList<string> paths)
    {
        if (paths is null || paths.Count == 0)
            return string.Empty;

        var sb = new StringBuilder(paths.Count * 48);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < paths.Count; i++)
        {
            string? rawPath = paths[i];
            if (rawPath is null || string.IsNullOrWhiteSpace(rawPath))
                continue;

            if (rawPath.IndexOf('\0') >= 0 || rawPath.IndexOf('\r') >= 0 || rawPath.IndexOf('\n') >= 0)
                continue;

            string? normalizedPath = TryNormalizeAbsolutePathForUri(rawPath);
            if (normalizedPath is null || !seen.Add(normalizedPath))
                continue;

            sb.Append("file://");
            AppendPercentEncodedFilePath(sb, normalizedPath);
            sb.Append("\r\n");
        }

        return sb.ToString();
    }

    /// <summary>
    /// Converts a UTF-16 character index in <paramref name="text"/> to its corresponding UTF-8 byte offset
    /// for <c>zwp_text_input_v3</c> IME operations. Clamps <paramref name="charIndex"/> to
    /// <c>[0, text.Length]</c> and snaps mid-surrogate-pair indices cleanly to the start of the surrogate pair.
    /// </summary>
    public static int Utf16CharIndexToUtf8ByteOffset(string? text, int charIndex)
    {
        if (text is null || text.Length == 0 || charIndex <= 0)
            return 0;

        int clampedIndex = charIndex >= text.Length ? text.Length : charIndex;

        // If charIndex falls between a valid high/low surrogate pair, snap back to the scalar start
        // so we never count a split surrogate as a bogus 3-byte U+FFFD replacement sequence.
        if (clampedIndex < text.Length &&
            char.IsHighSurrogate(text[clampedIndex - 1]) &&
            char.IsLowSurrogate(text[clampedIndex]))
        {
            clampedIndex--;
        }

        int utf8Bytes = 0;
        for (int i = 0; i < clampedIndex; i++)
        {
            char c = text[i];
            if (c <= 0x7F)
            {
                utf8Bytes += 1;
            }
            else if (c <= 0x7FF)
            {
                utf8Bytes += 2;
            }
            else if (char.IsHighSurrogate(c) && i + 1 < clampedIndex && char.IsLowSurrogate(text[i + 1]))
            {
                utf8Bytes += 4;
                i++;
            }
            else
            {
                utf8Bytes += 3;
            }
        }

        return utf8Bytes;
    }

    /// <summary>
    /// Converts a UTF-8 byte offset in <paramref name="text"/> (from <c>zwp_text_input_v3</c>)
    /// to its corresponding UTF-16 character index. Clamps cleanly to <c>[0, text.Length]</c> and
    /// never splits a UTF-8 multi-byte character or UTF-16 surrogate pair.
    /// </summary>
    public static int Utf8ByteOffsetToUtf16CharIndex(string? text, int utf8ByteOffset)
    {
        if (text is null || text.Length == 0 || utf8ByteOffset <= 0)
            return 0;

        int bytePos = 0;
        int i = 0;
        int length = text.Length;

        while (i < length)
        {
            if (bytePos >= utf8ByteOffset)
                return i;

            char c = text[i];
            int charStep;
            int byteStep;

            if (c <= 0x7F)
            {
                charStep = 1;
                byteStep = 1;
            }
            else if (c <= 0x7FF)
            {
                charStep = 1;
                byteStep = 2;
            }
            else if (char.IsHighSurrogate(c) && i + 1 < length && char.IsLowSurrogate(text[i + 1]))
            {
                charStep = 2;
                byteStep = 4;
            }
            else
            {
                charStep = 1;
                byteStep = 3;
            }

            if (bytePos + byteStep > utf8ByteOffset)
                return i;

            bytePos += byteStep;
            i += charStep;
        }

        return length;
    }

    /// <summary>
    /// Computes a clamped popup rectangle relative to a parent surface of size <paramref name="parentSize"/>,
    /// flipping around the anchor edge when space permits, sliding within bounds otherwise, and resizing
    /// if the popup exceeds the parent surface dimensions (mirroring <c>xdg_positioner</c> fallback behavior).
    /// </summary>
    public static MacRect ComputeClampedPopupRect(MacRect desiredRelative, MacSize parentSize)
    {
        float x = IsFinite(desiredRelative.X) ? desiredRelative.X : 0f;
        float y = IsFinite(desiredRelative.Y) ? desiredRelative.Y : 0f;
        float w = IsFinite(desiredRelative.Width) && desiredRelative.Width >= 1f ? desiredRelative.Width : 1f;
        float h = IsFinite(desiredRelative.Height) && desiredRelative.Height >= 1f ? desiredRelative.Height : 1f;

        if (!IsFinite(parentSize.Width) || !IsFinite(parentSize.Height) ||
            parentSize.Width <= 0f || parentSize.Height <= 0f)
        {
            return new MacRect(x, y, w, h);
        }

        float parentW = parentSize.Width;
        float parentH = parentSize.Height;

        if (w > parentW)
            w = parentW;
        if (h > parentH)
            h = parentH;

        if (x + w > parentW)
        {
            float flippedX = x - w;
            x = flippedX >= 0f && flippedX + w <= parentW
                ? flippedX
                : Math.Max(0f, parentW - w);
        }

        if (x < 0f)
            x = 0f;

        if (y + h > parentH)
        {
            float flippedY = y - h;
            y = flippedY >= 0f && flippedY + h <= parentH
                ? flippedY
                : Math.Max(0f, parentH - h);
        }

        if (y < 0f)
            y = 0f;

        return new MacRect(x, y, w, h);
    }

    /// <summary>
    /// Formats the XDG Desktop Portal <c>parent_window</c> identifier string for a Wayland
    /// (<c>wayland:&lt;exported_handle&gt;</c> via <c>xdg_foreign_v2</c>) or X11
    /// (<c>x11:&lt;hex_xid&gt;</c>) owner window handle.
    /// </summary>
    public static string FormatPortalParentWindow(
        IntPtr ownerHandle,
        bool isWaylandHandle,
        bool isX11Handle,
        Func<IntPtr, string?>? waylandHandleResolver = null)
    {
        if (ownerHandle == IntPtr.Zero)
            return string.Empty;

        if (isWaylandHandle)
        {
            string? exported = waylandHandleResolver?.Invoke(ownerHandle);
            if (exported is null || string.IsNullOrWhiteSpace(exported))
                return string.Empty;

            string trimmed = exported.Trim();
            const string WaylandPrefix = "wayland:";
            if (trimmed.StartsWith(WaylandPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string suffix = trimmed.Substring(WaylandPrefix.Length).Trim();
                return suffix.Length > 0 ? WaylandPrefix + suffix : string.Empty;
            }

            return WaylandPrefix + trimmed;
        }

        if (isX11Handle)
            return "x11:" + ownerHandle.ToInt64().ToString("x", CultureInfo.InvariantCulture);

        return string.Empty;
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private static string? TryParseSingleFileUriToLocalPath(string rawUri)
    {
        string pathPart;
        if (rawUri.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            string remainder = rawUri.Substring("file://".Length);
            int terminator = FindUriTerminator(remainder);
            if (terminator >= 0)
                remainder = remainder.Substring(0, terminator);

            if (remainder.StartsWith("/", StringComparison.Ordinal))
            {
                pathPart = remainder;
            }
            else
            {
                int firstSlash = remainder.IndexOf('/');
                if (firstSlash < 0)
                    return null;

                string authority = remainder.Substring(0, firstSlash);
                if (authority.Length == 0 ||
                    string.Equals(authority, "localhost", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(authority, Environment.MachineName, StringComparison.OrdinalIgnoreCase))
                {
                    pathPart = remainder.Substring(firstSlash);
                }
                else
                {
                    return null;
                }
            }
        }
        else if (rawUri.StartsWith("file:/", StringComparison.OrdinalIgnoreCase))
        {
            string remainder = rawUri.Substring("file:".Length);
            int terminator = FindUriTerminator(remainder);
            if (terminator >= 0)
                remainder = remainder.Substring(0, terminator);

            pathPart = remainder;
        }
        else
        {
            return null;
        }

        if (pathPart.Length == 0)
            return null;

        string decoded = PercentDecodeUtf8(pathPart);
        if (decoded.IndexOf('\0') >= 0)
            decoded = decoded.Replace("\0", string.Empty);

        return decoded.Length > 0 ? decoded : null;
    }

    private static int FindUriTerminator(string value)
    {
        int queryIndex = value.IndexOf('?');
        int fragmentIndex = value.IndexOf('#');
        if (queryIndex < 0)
            return fragmentIndex;
        if (fragmentIndex < 0)
            return queryIndex;
        return Math.Min(queryIndex, fragmentIndex);
    }

    private static string PercentDecodeUtf8(string input)
    {
        if (input.IndexOf('%') < 0)
            return input;

        var bytes = new List<byte>(input.Length);
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (c == '%' && i + 2 < input.Length)
            {
                int hi = ParseHexNibble(input[i + 1]);
                int lo = ParseHexNibble(input[i + 2]);
                if (hi >= 0 && lo >= 0)
                {
                    bytes.Add((byte)((hi << 4) | lo));
                    i += 2;
                    continue;
                }
            }

            if (c <= 0x7F)
            {
                bytes.Add((byte)c);
            }
            else
            {
                int charCount = char.IsHighSurrogate(c) &&
                                i + 1 < input.Length &&
                                char.IsLowSurrogate(input[i + 1])
                    ? 2
                    : 1;
                byte[] encoded = Encoding.UTF8.GetBytes(input.Substring(i, charCount));
                for (int b = 0; b < encoded.Length; b++)
                    bytes.Add(encoded[b]);
                if (charCount == 2)
                    i++;
            }
        }

        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private static int ParseHexNibble(char c)
    {
        if (c >= '0' && c <= '9')
            return c - '0';
        if (c >= 'a' && c <= 'f')
            return c - 'a' + 10;
        if (c >= 'A' && c <= 'F')
            return c - 'A' + 10;
        return -1;
    }

    private static string? TryNormalizeAbsolutePathForUri(string path)
    {
        if (path[0] == '/')
            return path;

        // Support Windows drive-letter absolute paths (e.g. C:\dir\file.txt) cleanly in cross-platform tests.
        if (path.Length >= 3 &&
            ((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z')) &&
            path[1] == ':' &&
            (path[2] == '\\' || path[2] == '/'))
        {
            return "/" + path.Replace('\\', '/');
        }

        return null;
    }

    private static void AppendPercentEncodedFilePath(StringBuilder sb, string absolutePath)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(absolutePath);
        for (int i = 0; i < utf8.Length; i++)
        {
            byte b = utf8[i];
            if (IsUnescapedFileUriPathByte(b))
            {
                sb.Append((char)b);
            }
            else
            {
                sb.Append('%');
                sb.Append(UpperHexDigits[(b >> 4) & 0xF]);
                sb.Append(UpperHexDigits[b & 0xF]);
            }
        }
    }

    private static bool IsUnescapedFileUriPathByte(byte b)
    {
        if ((b >= (byte)'A' && b <= (byte)'Z') ||
            (b >= (byte)'a' && b <= (byte)'z') ||
            (b >= (byte)'0' && b <= (byte)'9'))
        {
            return true;
        }

        return b == (byte)'/' ||
               b == (byte)'-' ||
               b == (byte)'.' ||
               b == (byte)'_' ||
               b == (byte)'~' ||
               b == (byte)':';
    }
}

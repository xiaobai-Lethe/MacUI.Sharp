namespace MacUI.Sharp.Primitives;

/// <summary>
/// Represents a 2D point in device-independent pixels (DIP).
/// </summary>
public readonly record struct MacPoint(float X, float Y)
{
    public static MacPoint Zero => new(0f, 0f);

    public MacPoint Offset(float dx, float dy) => new(X + dx, Y + dy);

    public static MacPoint operator +(MacPoint a, MacPoint b) => new(a.X + b.X, a.Y + b.Y);
    public static MacPoint operator -(MacPoint a, MacPoint b) => new(a.X - b.X, a.Y - b.Y);
}

/// <summary>
/// Represents a 2D size in device-independent pixels (DIP).
/// </summary>
public readonly record struct MacSize(float Width, float Height)
{
    public static MacSize Zero => new(0f, 0f);
    public static MacSize Infinity => new(float.PositiveInfinity, float.PositiveInfinity);

    public bool IsEmpty => Width <= 0f || Height <= 0f;

    public MacSize Deflate(MacThickness thickness) =>
        new(Math.Max(0f, Width - thickness.Horizontal), Math.Max(0f, Height - thickness.Vertical));

    public MacSize Inflate(MacThickness thickness) =>
        new(Math.Max(0f, Width + thickness.Horizontal), Math.Max(0f, Height + thickness.Vertical));
}

/// <summary>
/// Represents an axis-aligned rectangle in device-independent pixels (DIP).
/// </summary>
public readonly record struct MacRect(float X, float Y, float Width, float Height)
{
    public static MacRect Empty => new(0f, 0f, 0f, 0f);

    public MacRect(MacPoint location, MacSize size)
        : this(location.X, location.Y, size.Width, size.Height)
    {
    }

    public float Left => X;
    public float Top => Y;
    public float Right => X + Width;
    public float Bottom => Y + Height;
    public float CenterX => X + Width * 0.5f;
    public float CenterY => Y + Height * 0.5f;
    public MacPoint Location => new(X, Y);
    public MacPoint Center => new(CenterX, CenterY);
    public MacSize Size => new(Width, Height);
    public bool IsEmpty => Width <= 0f || Height <= 0f;

    public bool Contains(MacPoint point) =>
        point.X >= X && point.X <= Right && point.Y >= Y && point.Y <= Bottom;

    public bool Contains(float x, float y) =>
        x >= X && x <= Right && y >= Y && y <= Bottom;

    public MacRect Deflate(MacThickness thickness) =>
        new(
            X + thickness.Left,
            Y + thickness.Top,
            Math.Max(0f, Width - thickness.Horizontal),
            Math.Max(0f, Height - thickness.Vertical));

    public MacRect Deflate(float uniform) => Deflate(new MacThickness(uniform));

    public MacRect Inflate(float dx, float dy) =>
        new(X - dx, Y - dy, Math.Max(0f, Width + dx * 2f), Math.Max(0f, Height + dy * 2f));

    public MacRect Offset(float dx, float dy) => new(X + dx, Y + dy, Width, Height);

    public MacRect Intersect(MacRect other)
    {
        float left = Math.Max(Left, other.Left);
        float top = Math.Max(Top, other.Top);
        float right = Math.Min(Right, other.Right);
        float bottom = Math.Min(Bottom, other.Bottom);
        return right > left && bottom > top
            ? new MacRect(left, top, right - left, bottom - top)
            : Empty;
    }

    public bool IntersectsWith(MacRect other) =>
        Left < other.Right && Right > other.Left && Top < other.Bottom && Bottom > other.Top;
}

/// <summary>
/// Represents margin or padding thickness around a rectangle.
/// </summary>
public readonly record struct MacThickness(float Left, float Top, float Right, float Bottom)
{
    public static MacThickness Zero => new(0f, 0f, 0f, 0f);

    public MacThickness(float uniform)
        : this(uniform, uniform, uniform, uniform)
    {
    }

    public MacThickness(float horizontal, float vertical)
        : this(horizontal, vertical, horizontal, vertical)
    {
    }

    public float Horizontal => Left + Right;
    public float Vertical => Top + Bottom;
}

/// <summary>
/// Represents per-corner radii in device-independent pixels (DIP).
/// </summary>
public readonly record struct MacCornerRadius(float TopLeft, float TopRight, float BottomRight, float BottomLeft)
{
    public static MacCornerRadius Zero => new(0f);

    public MacCornerRadius(float uniform)
        : this(uniform, uniform, uniform, uniform)
    {
    }

    public bool IsUniform =>
        Math.Abs(TopLeft - TopRight) < 0.001f &&
        Math.Abs(TopLeft - BottomRight) < 0.001f &&
        Math.Abs(TopLeft - BottomLeft) < 0.001f;

    public float MaxRadius => Math.Max(Math.Max(TopLeft, TopRight), Math.Max(BottomRight, BottomLeft));
}

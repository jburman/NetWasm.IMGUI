using System;

namespace NetWasm.IMGUI;

/// <summary>Axis-aligned rectangle in logical CSS pixels (top-left origin, +X right, +Y down).</summary>
public struct Rect : IEquatable<Rect>
{
    public float X;
    public float Y;
    public float Width;
    public float Height;

    public static readonly Rect Empty = new(0f, 0f, 0f, 0f);

    public Rect(float x, float y, float width, float height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public readonly float Left => X;
    public readonly float Top => Y;
    public readonly float Right => X + Width;
    public readonly float Bottom => Y + Height;
    public readonly Vec2 Position => new(X, Y);
    public readonly Vec2 Size => new(Width, Height);
    public readonly Vec2 Center => new(X + Width * 0.5f, Y + Height * 0.5f);
    public readonly bool IsEmpty => Width <= 0f || Height <= 0f;

    public readonly bool Contains(float px, float py) =>
        px >= X && py >= Y && px < X + Width && py < Y + Height;

    public readonly bool Contains(Vec2 p) => Contains(p.X, p.Y);

    public readonly Rect Deflate(EdgeInsets insets)
    {
        float w = MathF.Max(0f, Width - insets.Horizontal);
        float h = MathF.Max(0f, Height - insets.Vertical);
        return new Rect(X + insets.Left, Y + insets.Top, w, h);
    }

    public readonly Rect Deflate(float all) => Deflate(new EdgeInsets(all));

    public readonly Rect Inflate(float all) =>
        new(X - all, Y - all, MathF.Max(0f, Width + all * 2f), MathF.Max(0f, Height + all * 2f));

    public readonly Rect Translate(float dx, float dy) =>
        new(X + dx, Y + dy, Width, Height);

    public static Rect Intersect(Rect a, Rect b)
    {
        float minX = MathF.Max(a.X, b.X);
        float minY = MathF.Max(a.Y, b.Y);
        float maxX = MathF.Min(a.Right, b.Right);
        float maxY = MathF.Min(a.Bottom, b.Bottom);
        return maxX > minX && maxY > minY
            ? new Rect(minX, minY, maxX - minX, maxY - minY)
            : new Rect(minX, minY, 0f, 0f);
    }

    public static bool operator ==(Rect a, Rect b) =>
        a.X == b.X && a.Y == b.Y && a.Width == b.Width && a.Height == b.Height;
    public static bool operator !=(Rect a, Rect b) => !(a == b);

    public readonly bool Equals(Rect other) => this == other;
    public override readonly bool Equals(object? obj) => obj is Rect other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(X, Y, Width, Height);
}

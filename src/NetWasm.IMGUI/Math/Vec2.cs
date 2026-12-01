using System;

namespace NetWasm.IMGUI;

/// <summary>2D scalar float vector in logical CSS pixels.</summary>
public struct Vec2 : IEquatable<Vec2>
{
    public float X;
    public float Y;

    public static readonly Vec2 Zero = new(0f, 0f);
    public static readonly Vec2 One = new(1f, 1f);

    public Vec2(float x, float y)
    {
        X = x;
        Y = y;
    }

    public readonly float LengthSquared() => X * X + Y * Y;
    public readonly float Length() => MathF.Sqrt(X * X + Y * Y);

    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator *(Vec2 a, float s) => new(a.X * s, a.Y * s);
    public static Vec2 operator /(Vec2 a, float s) => new(a.X / s, a.Y / s);
    public static bool operator ==(Vec2 a, Vec2 b) => a.X == b.X && a.Y == b.Y;
    public static bool operator !=(Vec2 a, Vec2 b) => !(a == b);

    public readonly bool Equals(Vec2 other) => X == other.X && Y == other.Y;
    public override readonly bool Equals(object? obj) => obj is Vec2 other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(X, Y);

    public static Vec2 Min(Vec2 a, Vec2 b) => new(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y));
    public static Vec2 Max(Vec2 a, Vec2 b) => new(MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y));
    public static Vec2 Lerp(Vec2 a, Vec2 b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
}

using System;

namespace NetWasm.IMGUI;

/// <summary>Box padding/margin insets in logical pixels.</summary>
public struct EdgeInsets : IEquatable<EdgeInsets>
{
    public float Left;
    public float Top;
    public float Right;
    public float Bottom;

    public static readonly EdgeInsets Zero = new(0f);

    public EdgeInsets(float all)
    {
        Left = Top = Right = Bottom = all;
    }

    public EdgeInsets(float horizontal, float vertical)
    {
        Left = Right = horizontal;
        Top = Bottom = vertical;
    }

    public EdgeInsets(float left, float top, float right, float bottom)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }

    public readonly float Horizontal => Left + Right;
    public readonly float Vertical => Top + Bottom;

    public static implicit operator EdgeInsets(float all) => new(all);
    public static implicit operator EdgeInsets(int all) => new((float)all);

    public readonly bool Equals(EdgeInsets other) =>
        Left == other.Left && Top == other.Top && Right == other.Right && Bottom == other.Bottom;
    public override readonly bool Equals(object? obj) => obj is EdgeInsets other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(Left, Top, Right, Bottom);
}

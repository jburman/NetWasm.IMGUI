using System;

namespace NetWasm.IMGUI;

/// <summary>Per-corner border radii in logical pixels, packed into 4 bytes (TL | TR&lt;&lt;8 | BR&lt;&lt;16 | BL&lt;&lt;24).</summary>
public readonly struct CornerRadii : IEquatable<CornerRadii>
{
    public readonly byte TopLeft;
    public readonly byte TopRight;
    public readonly byte BottomRight;
    public readonly byte BottomLeft;

    public static readonly CornerRadii Zero = new(0);

    public CornerRadii(byte all)
    {
        TopLeft = all;
        TopRight = all;
        BottomRight = all;
        BottomLeft = all;
    }

    public CornerRadii(float all) : this(ClampByte(all))
    {
    }

    public CornerRadii(float topLeft, float topRight, float bottomRight, float bottomLeft)
    {
        TopLeft = ClampByte(topLeft);
        TopRight = ClampByte(topRight);
        BottomRight = ClampByte(bottomRight);
        BottomLeft = ClampByte(bottomLeft);
    }

    public uint Pack() =>
        (uint)TopLeft
        | ((uint)TopRight << 8)
        | ((uint)BottomRight << 16)
        | ((uint)BottomLeft << 24);

    private static byte ClampByte(float v) => (byte)Math.Clamp((int)MathF.Round(v), 0, 255);

    public static implicit operator CornerRadii(float all) => new(all);
    public static implicit operator CornerRadii(int all) => new((float)all);

    public bool Equals(CornerRadii other) => Pack() == other.Pack();
    public override bool Equals(object? obj) => obj is CornerRadii other && Equals(other);
    public override int GetHashCode() => (int)Pack();
}

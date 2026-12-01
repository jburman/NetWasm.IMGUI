namespace NetWasm.IMGUI.Drawing;

/// <summary>8-bit primitive discriminant stored in DrawPrimitive.FlagsAndClip bits 16..23.</summary>
public enum PrimitiveType : byte
{
    RoundedRect = 0,
    Glyph = 1,
    Image = 2,
    DropShadow = 3,
    Line = 4,
    Circle = 5,
}

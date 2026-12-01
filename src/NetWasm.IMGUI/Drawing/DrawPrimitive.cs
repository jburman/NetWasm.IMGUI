using System.Runtime.InteropServices;

namespace NetWasm.IMGUI.Drawing;

/// <summary>
/// 64-byte (4 x vec4&lt;f32&gt;) GPU instance primitive matching the WGSL storage buffer layout.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct DrawPrimitive
{
    // vec4 0: Logical pixel bounds (for Line: X,Y = Point A; W,H = Point B)
    public float X;
    public float Y;
    public float W;
    public float H;

    // vec4 1: Normalized UVs (u0, v0, u1, v1) for Glyph / Image
    public float U0;
    public float V0;
    public float U1;
    public float V1;

    // vec4 2: Packed colors & metadata
    public uint FillColor;      // RGBA8 little-endian (unpack4x8unorm)
    public uint BorderColor;    // RGBA8 little-endian (unpack4x8unorm)
    public uint CornerRadii;    // 4 x byte: TL | (TR << 8) | (BR << 16) | (BL << 24)
    public uint FlagsAndClip;   // Bits 0..15: ClipRectIndex | Bits 16..23: PrimitiveType | Bits 24..31: Flags

    // vec4 3: Effect parameters
    public float BorderWidth;   // Stroke width in logical px (drawn inset from box edge)
    public float BlurRadius;    // DropShadow Gaussian sigma / softness in logical px
    public float Param0;        // Line thickness, or Circle inner radius (ring)
    public float Param1;        // Reserved (0f)

    public static uint PackFlagsAndClip(ushort clipIndex, PrimitiveType type, byte flags = 0) =>
        (uint)clipIndex | ((uint)type << 16) | ((uint)flags << 24);
}

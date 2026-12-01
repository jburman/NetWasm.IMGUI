using System.Runtime.InteropServices;

namespace NetWasm.IMGUI.Text;

public enum FontFamily : int
{
    Sans = 0,
    Mono = 1,
}

/// <summary>40-byte glyph metric record returned in logical CSS pixels from JS atlas rasterization.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct GlyphMetric
{
    public uint Codepoint;
    public float U0;
    public float V0;
    public float U1;
    public float V1;
    public float AdvanceX;
    public float BearingX;
    public float BearingY;
    public float Width;
    public float Height;
}

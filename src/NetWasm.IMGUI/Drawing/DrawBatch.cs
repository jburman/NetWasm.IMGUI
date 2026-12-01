using System.Runtime.InteropServices;

namespace NetWasm.IMGUI.Drawing;

/// <summary>16-byte GPU draw batch descriptor preventing invalid bindless texture indexing in WebGPU.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DrawBatch
{
    public uint StartInstance;  // First index in DrawPrimitive[]
    public uint InstanceCount;  // Number of instances to draw
    public uint TextureId;      // 0 = Default (Glyph Atlas only); >0 = User texture handle bound to slot 1
    public uint Reserved;
}

using System.Runtime.InteropServices;

namespace NetWasm.IMGUI.Drawing;

/// <summary>16-byte logical pixel scissor rectangle evaluated in the WGSL fragment shader.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct GpuClipRect
{
    public float MinX;
    public float MinY;
    public float MaxX;
    public float MaxY;

    public GpuClipRect(float minX, float minY, float maxX, float maxY)
    {
        MinX = minX;
        MinY = minY;
        MaxX = maxX;
        MaxY = maxY;
    }

    public static GpuClipRect FromRect(Rect r) => new(r.X, r.Y, r.Right, r.Bottom);

    public readonly Rect ToRect() => new(MinX, MinY, MaxX - MinX, MaxY - MinY);

    public readonly bool Contains(float x, float y) =>
        x >= MinX && y >= MinY && x < MaxX && y < MaxY;

    public static GpuClipRect Intersect(GpuClipRect a, GpuClipRect b)
    {
        float minX = a.MinX > b.MinX ? a.MinX : b.MinX;
        float minY = a.MinY > b.MinY ? a.MinY : b.MinY;
        float maxX = a.MaxX < b.MaxX ? a.MaxX : b.MaxX;
        float maxY = a.MaxY < b.MaxY ? a.MaxY : b.MaxY;
        if (maxX < minX) maxX = minX;
        if (maxY < minY) maxY = minY;
        return new GpuClipRect(minX, minY, maxX, maxY);
    }
}

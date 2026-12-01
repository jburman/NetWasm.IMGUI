using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using NetWasm.IMGUI.Drawing;
using NetWasm.IMGUI.Input;
using NetWasm.IMGUI.Text;
using Xunit;

namespace NetWasm.IMGUI.Tests;

public class AbiLayoutTests
{
    [Fact]
    public void StructSizesMatchGpuAndInteropAbi()
    {
        Assert.Equal(64, Unsafe.SizeOf<DrawPrimitive>());
        Assert.Equal(16, Unsafe.SizeOf<DrawBatch>());
        Assert.Equal(16, Unsafe.SizeOf<GpuClipRect>());
        Assert.Equal(24, Unsafe.SizeOf<InputEvent>());
        Assert.Equal(40, Unsafe.SizeOf<GlyphMetric>());
    }

    [Fact]
    public void DrawPrimitiveFieldOffsetsMatchWgslStorageLayout()
    {
        Assert.Equal(0, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.X)));
        Assert.Equal(4, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.Y)));
        Assert.Equal(8, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.W)));
        Assert.Equal(12, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.H)));

        Assert.Equal(16, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.U0)));
        Assert.Equal(20, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.V0)));
        Assert.Equal(24, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.U1)));
        Assert.Equal(28, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.V1)));

        Assert.Equal(32, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.FillColor)));
        Assert.Equal(36, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.BorderColor)));
        Assert.Equal(40, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.CornerRadii)));
        Assert.Equal(44, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.FlagsAndClip)));

        Assert.Equal(48, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.BorderWidth)));
        Assert.Equal(52, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.BlurRadius)));
        Assert.Equal(56, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.Param0)));
        Assert.Equal(60, (int)Marshal.OffsetOf<DrawPrimitive>(nameof(DrawPrimitive.Param1)));
    }

    [Fact]
    public void Color32PacksLittleEndianRgbaMatchingUnpack4x8unorm()
    {
        var c = new Color32(0x11, 0x22, 0x33, 0x44);
        Assert.Equal(0x44332211u, c.Packed);
        Assert.Equal(0x11, c.R);
        Assert.Equal(0x22, c.G);
        Assert.Equal(0x33, c.B);
        Assert.Equal(0x44, c.A);
    }

    [Fact]
    public void CornerRadiiPacksFourBytes()
    {
        var r = new CornerRadii(2, 4, 6, 8);
        Assert.Equal(0x08060402u, r.Pack());
    }

    [Fact]
    public void DrawPrimitivePackFlagsAndClip()
    {
        uint packed = DrawPrimitive.PackFlagsAndClip(0x1234, PrimitiveType.DropShadow, 0xAB);
        Assert.Equal(0x1234u, packed & 0xFFFFu);
        Assert.Equal((uint)PrimitiveType.DropShadow, (packed >> 16) & 0xFFu);
        Assert.Equal(0xABu, (packed >> 24) & 0xFFu);
    }
}

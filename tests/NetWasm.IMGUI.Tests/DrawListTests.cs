using NetWasm.IMGUI.Drawing;
using Xunit;

namespace NetWasm.IMGUI.Tests;

public class DrawListTests
{
    [Fact]
    public void BuildMergedBuffersOrdersLayersAndCoalescesBatches()
    {
        var list = new DrawList();
        list.Reset(800, 600);

        list.CurrentLayer = ZLayer.Popup;
        list.AddRoundedRect(new Rect(10, 10, 50, 50), Color32.Red);

        list.CurrentLayer = ZLayer.Background;
        list.AddRoundedRect(new Rect(0, 0, 800, 600), Color32.Black);

        list.CurrentLayer = ZLayer.Content;
        list.AddRoundedRect(new Rect(20, 20, 100, 40), Color32.Blue);
        list.AddImage(new Rect(30, 30, 32, 32), textureId: 7, Color32.White);
        list.AddImage(new Rect(70, 30, 32, 32), textureId: 7, Color32.White);
        list.AddRoundedRect(new Rect(120, 20, 40, 40), Color32.Green);

        list.BuildMergedBuffers();

        var prims = list.MergedPrimitives;
        var batches = list.MergedBatches;

        Assert.Equal(6, prims.Length);
        // Order: Background (Black), Content (Blue, Img7, Img7, Green), Popup (Red)
        Assert.Equal(Color32.Black.Packed, prims[0].FillColor);
        Assert.Equal(Color32.Blue.Packed, prims[1].FillColor);
        Assert.Equal(Color32.White.Packed, prims[2].FillColor);
        Assert.Equal(Color32.White.Packed, prims[3].FillColor);
        Assert.Equal(Color32.Green.Packed, prims[4].FillColor);
        Assert.Equal(Color32.Red.Packed, prims[5].FillColor);

        // Batches: [0..2 tex=0], [2..4 tex=7], [4..6 tex=0]
        Assert.Equal(3, batches.Length);
        Assert.Equal(0u, batches[0].StartInstance);
        Assert.Equal(2u, batches[0].InstanceCount);
        Assert.Equal(0u, batches[0].TextureId);

        Assert.Equal(2u, batches[1].StartInstance);
        Assert.Equal(2u, batches[1].InstanceCount);
        Assert.Equal(7u, batches[1].TextureId);

        Assert.Equal(4u, batches[2].StartInstance);
        Assert.Equal(2u, batches[2].InstanceCount);
        Assert.Equal(0u, batches[2].TextureId);
    }

    [Fact]
    public void ClipStackIntersectsNestedRectangles()
    {
        var list = new DrawList();
        list.Reset(800, 600);

        ushort c1 = list.PushClipRect(new Rect(100, 100, 300, 200));
        ushort c2 = list.PushClipRect(new Rect(200, 50, 300, 200));

        Assert.Equal(1, c1);
        Assert.Equal(2, c2);
        var r2 = list.ClipRects[c2];
        Assert.Equal(200f, r2.MinX);
        Assert.Equal(100f, r2.MinY);
        Assert.Equal(400f, r2.MaxX);
        Assert.Equal(250f, r2.MaxY);

        list.PopClipRect();
        Assert.Equal(c1, list.Clips.CurrentIndex);
        list.PopClipRect();
        Assert.Equal(0, list.Clips.CurrentIndex);
    }
}

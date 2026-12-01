using System;
using NetWasm.IMGUI.Context;
using NetWasm.IMGUI.Drawing;
using NetWasm.IMGUI.Input;
using NetWasm.IMGUI.Layout;
using NetWasm.IMGUI.Text;
using Xunit;

namespace NetWasm.IMGUI.Tests;

public class LayoutEngineTests
{
    private static void SeedAscii(ImGuiContext ctx, float fontSize = 14f, float charWidth = 8f)
    {
        for (uint cp = 32; cp <= 126; cp++)
        {
            ctx.Glyphs.Put(FontFamily.Sans, fontSize, new GlyphMetric
            {
                Codepoint = cp,
                U0 = 0.01f, V0 = 0.01f, U1 = 0.02f, V1 = 0.02f,
                AdvanceX = charWidth,
                BearingX = 0f,
                BearingY = 11f,
                Width = 7f,
                Height = 12f,
            });
        }
    }

    [Fact]
    public void RowDistributesGrowWeightsRespectingPaddingAndGap()
    {
        var ctx = new ImGuiContext();
        ctx.Input.SetInitialViewport(800, 600, 1f);
        ctx.BeginFrame(ReadOnlySpan<InputEvent>.Empty, 0.016f);

        int nLeft, nGrow1, nGrow2;
        using (ctx.Row(new BoxStyle
        {
            Width = SizeSpec.Grow(),
            Height = 100,
            Padding = new EdgeInsets(20),
            Gap = 10,
        }))
        {
            nLeft = ctx.Layout.AddLeaf(new BoxStyle { Width = 100, Height = 50 });
            nGrow1 = ctx.Layout.AddLeaf(new BoxStyle { Width = SizeSpec.Grow(1f), Height = 50 });
            nGrow2 = ctx.Layout.AddLeaf(new BoxStyle { Width = SizeSpec.Grow(2f), Height = 50 });
        }

        ctx.EndFrame();

        // Inner width = 800 - 40 = 760. Fixed = 100, Gaps = 2*10 = 20 -> remaining = 640? Wait: 760 - 120 = 640?
        // Wait: 640 split 1:2 -> 213.333 and 426.666
        var rLeft = ctx.Layout.GetNode(nLeft).FinalRect;
        var r1 = ctx.Layout.GetNode(nGrow1).FinalRect;
        var r2 = ctx.Layout.GetNode(nGrow2).FinalRect;

        Assert.Equal(20f, rLeft.X, 1);
        Assert.Equal(100f, rLeft.Width, 1);
        Assert.Equal(130f, r1.X, 1);
        Assert.Equal(640f / 3f, r1.Width, 1);
        Assert.Equal(640f * 2f / 3f, r2.Width, 1);
        Assert.Equal(800f - 20f, r2.Right, 1);
    }

    [Fact]
    public void WrappedTextInsideGrowColumnExpandsFitParentHeight()
    {
        var ctx = new ImGuiContext();
        ctx.Input.SetInitialViewport(300, 600, 1f);
        SeedAscii(ctx, 14f, 10f);

        ctx.BeginFrame(ReadOnlySpan<InputEvent>.Empty, 0.016f);

        int cardIdx, textIdx;
        using (var card = ctx.Column(new BoxStyle
        {
            Width = 220,
            Height = SizeSpec.Fit(),
            Padding = new EdgeInsets(10),
        }))
        {
            cardIdx = card.NodeIndex;
            textIdx = ctx.Layout.AddTextLeaf(
                new BoxStyle { Width = SizeSpec.Grow(), Height = SizeSpec.Fit() },
                "Alpha Beta Gamma Delta Epsilon".AsSpan(),
                FontFamily.Sans,
                14f,
                Color32.White,
                wordWrap: true);
        }

        ctx.EndFrame();

        var textNode = ctx.Layout.GetNode(textIdx);
        var cardNode = ctx.Layout.GetNode(cardIdx);

        // Card inner width = 200 (20 chars/line at 10px). "Alpha Beta Gamma Delta Epsilon" wraps to >= 2 lines.
        Assert.True(textNode.WrappedLineCount >= 2);
        float expectedLineH = DefaultTextShaper.Instance.GetLineHeight(FontFamily.Sans, 14f);
        Assert.Equal(textNode.WrappedLineCount * expectedLineH, textNode.FinalH, 1);
        Assert.Equal(textNode.FinalH + 20f, cardNode.FinalH, 1);
    }

    [Fact]
    public void ScrollAreaClampsScrollOffsetAgainstContentHeight()
    {
        var ctx = new ImGuiContext();
        ctx.Input.SetInitialViewport(400, 200, 1f);
        ctx.BeginFrame(ReadOnlySpan<InputEvent>.Empty, 0.016f);

        int scrollIdx;
        using (var s = ctx.Box(new BoxStyle
        {
            Direction = LayoutDirection.Column,
            Width = 200,
            Height = 100,
            IsScrollArea = true,
            ClipContent = true,
            ScrollY = 9999f, // far past bottom
        }))
        {
            scrollIdx = s.NodeIndex;
            for (int i = 0; i < 5; i++)
            {
                ctx.Layout.AddLeaf(new BoxStyle { Width = 180, Height = 50 });
            }
        }

        ctx.EndFrame();

        var node = ctx.Layout.GetNode(scrollIdx);
        Assert.Equal(250f, node.ContentH, 1);
        Assert.Equal(100f, node.FinalH, 1);
        Assert.Equal(150f, node.Style.ScrollY, 1); // clamped to 250 - 100 = 150
    }

    [Fact]
    public void SteadyStateLayoutFramePerformsZeroManagedAllocations()
    {
        var ctx = new ImGuiContext();
        ctx.Input.SetInitialViewport(1024, 768, 2f);
        SeedAscii(ctx, 14f, 8f);

        void RunOneFrame()
        {
            ctx.BeginFrame(ReadOnlySpan<InputEvent>.Empty, 0.016f);
            using (ctx.Column(new BoxStyle
            {
                Width = SizeSpec.Grow(),
                Height = SizeSpec.Grow(),
                Padding = 12,
                Gap = 8,
                Background = ctx.Theme.SurfaceBg,
            }))
            {
                using (ctx.Row(new BoxStyle { Width = SizeSpec.Grow(), Height = 36, Gap = 8 }))
                {
                    ctx.Layout.AddTextLeaf(
                        new BoxStyle { Width = SizeSpec.Grow(), Height = 36, Background = ctx.Theme.ControlBg, CornerRadii = 6 },
                        "Toolbar Item".AsSpan(),
                        FontFamily.Sans, 14f, Color32.White,
                        TextAlign.Center, verticalCenter: true);
                }

                using (var canvas = ctx.Canvas("plot", new BoxStyle { Width = SizeSpec.Grow(), Height = SizeSpec.Grow() }, out _))
                {
                    canvas.RoundedRect(new Rect(10, 10, 100, 60), Color32.Blue, 6);
                    canvas.Line(new Vec2(0, 0), new Vec2(120, 80), Color32.Cyan, 2f);
                    canvas.Circle(new Vec2(60, 40), 16f, Color32.Yellow);
                }
            }
            ctx.EndFrame();
        }

        // Warm up arenas
        RunOneFrame();
        RunOneFrame();

        long before = GC.GetAllocatedBytesForCurrentThread();
        RunOneFrame();
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
    }
}

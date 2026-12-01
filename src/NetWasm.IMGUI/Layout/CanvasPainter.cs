using System;
using NetWasm.IMGUI.Context;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.Layout;

/// <summary>
/// Zero-allocation deferred local-coordinate canvas painter attached to a layout node.
/// All coordinates are relative to the node's finalized top-left corner.
/// </summary>
public readonly ref struct CanvasPainter
{
    private readonly LayoutEngine _layout;
    public int NodeIndex { get; }
    public Rect LastRect { get; }

    internal CanvasPainter(LayoutEngine layout, int nodeIndex, Rect lastRect)
    {
        _layout = layout;
        NodeIndex = nodeIndex;
        LastRect = lastRect;
    }

    public void RoundedRect(Rect rect, Color32 fill, CornerRadii radii = default, Color32 borderColor = default, float borderWidth = 0f)
    {
        _layout.AddPaintCmd(NodeIndex, new PaintCmd
        {
            Type = PaintCmdType.RoundedRect,
            X = rect.X,
            Y = rect.Y,
            W = rect.Width,
            H = rect.Height,
            FillColor = fill,
            BorderColor = borderColor,
            CornerRadii = radii,
            BorderWidth = borderWidth,
        });
    }

    public void DropShadow(Rect rect, Color32 color, float blurRadius, CornerRadii radii = default)
    {
        _layout.AddPaintCmd(NodeIndex, new PaintCmd
        {
            Type = PaintCmdType.DropShadow,
            X = rect.X,
            Y = rect.Y,
            W = rect.Width,
            H = rect.Height,
            FillColor = color,
            BlurRadius = blurRadius,
            CornerRadii = radii,
        });
    }

    public void Line(Vec2 start, Vec2 end, Color32 color, float thickness = 1f)
    {
        _layout.AddPaintCmd(NodeIndex, new PaintCmd
        {
            Type = PaintCmdType.Line,
            X = start.X,
            Y = start.Y,
            W = end.X,
            H = end.Y,
            FillColor = color,
            Param0 = thickness,
        });
    }

    public void Circle(Vec2 center, float radius, Color32 fill, Color32 borderColor = default, float borderWidth = 0f, float innerRadius = 0f)
    {
        _layout.AddPaintCmd(NodeIndex, new PaintCmd
        {
            Type = PaintCmdType.Circle,
            X = center.X,
            Y = center.Y,
            W = radius,
            FillColor = fill,
            BorderColor = borderColor,
            BorderWidth = borderWidth,
            Param0 = innerRadius,
        });
    }

    public void Image(Rect rect, uint textureId, Color32 tint, float u0 = 0f, float v0 = 0f, float u1 = 1f, float v1 = 1f, CornerRadii radii = default)
    {
        _layout.AddPaintCmd(NodeIndex, new PaintCmd
        {
            Type = PaintCmdType.Image,
            X = rect.X,
            Y = rect.Y,
            W = rect.Width,
            H = rect.Height,
            TextureId = textureId,
            FillColor = tint,
            U0 = u0,
            V0 = v0,
            U1 = u1,
            V1 = v1,
            CornerRadii = radii,
        });
    }

    public void Text(Vec2 pos, ReadOnlySpan<char> text, Color32 color, float fontSize = 14f, FontFamily family = FontFamily.Sans)
    {
        _layout.AddPaintCmd(NodeIndex, new PaintCmd
        {
            Type = PaintCmdType.Text,
            X = pos.X,
            Y = pos.Y,
            FillColor = color,
            FontFamily = family,
            FontSize = fontSize,
        }, text);
    }

    public void Dispose()
    {
        // Leaf painter; nothing to pop
    }
}

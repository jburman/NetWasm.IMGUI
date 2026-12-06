using System;
using NetWasm.IMGUI.Drawing;
using NetWasm.IMGUI.Input;
using NetWasm.IMGUI.Layout;

namespace NetWasm.IMGUI.Context;

public readonly ref struct ScrollScope
{
    private readonly ImGuiContext _ctx;
    public int NodeIndex { get; }

    internal ScrollScope(ImGuiContext ctx, int nodeIndex)
    {
        _ctx = ctx;
        NodeIndex = nodeIndex;
    }

    public void Dispose()
    {
        _ctx.EndScrollArea(NodeIndex);
    }
}

public sealed partial class ImGuiContext
{
    public ScrollScope ScrollArea(
        string id,
        SizeSpec? width = null,
        SizeSpec? height = null,
        float padding = 6f,
        float gap = 4f,
        Color32? background = null,
        Color32? borderColor = null,
        float borderWidth = 0f,
        CornerRadii radii = default)
    {
        uint wid = GetId(id);
        ref var ws = ref States.GetOrCreate(wid, FrameIndex);

        if (HitTests.TryGetPreviousRect(wid, out var prevRect, out var prevClip))
        {
            bool pointerInside = prevClip.Contains(Input.PointerPos.X, Input.PointerPos.Y)
                && prevRect.Contains(Input.PointerPos);
            if (pointerInside && !HitTests.IsBlockedByHigherLayer(Input.PointerPos, CurrentZLayer))
            {
                if (!Input.ConsumedWheel && (MathF.Abs(Input.WheelDelta.Y) > 0.01f || MathF.Abs(Input.WheelDelta.X) > 0.01f))
                {
                    ws.ScrollY += Input.WheelDelta.Y;
                    ws.ScrollX += Input.WheelDelta.X;
                    if (ws.ScrollY < 0f) ws.ScrollY = 0f;
                    if (ws.ScrollX < 0f) ws.ScrollX = 0f;
                    Input.ConsumedWheel = true;
                    RequestRedraw();
                }
                else if (Input.IsTouchPointer && Input.IsMouseDown(MouseButton.Left) && ActiveId == 0 && !Input.ConsumedPointer &&
                         (MathF.Abs(Input.PointerDelta.Y) > 0.01f || MathF.Abs(Input.PointerDelta.X) > 0.01f))
                {
                    ws.ScrollY = MathF.Max(0f, ws.ScrollY - Input.PointerDelta.Y);
                    ws.ScrollX = MathF.Max(0f, ws.ScrollX - Input.PointerDelta.X);
                    Input.ConsumedPointer = true;
                    RequestRedraw();
                }
            }
        }

        var style = BoxStyle.Default;
        style.Direction = LayoutDirection.Column;
        style.Width = width ?? SizeSpec.Grow();
        style.Height = height ?? SizeSpec.Grow();
        style.Padding = padding;
        style.Gap = gap;
        style.Background = background ?? Color32.Transparent;
        style.BorderColor = borderColor ?? Color32.Transparent;
        style.BorderWidth = borderWidth;
        style.CornerRadii = radii;
        style.ClipContent = true;
        style.IsScrollArea = true;
        style.ScrollX = ws.ScrollX;
        style.ScrollY = ws.ScrollY;

        int nodeIdx = Layout.BeginContainer(in style, wid, isInteractive: false, blocksPointer: false);
        return new ScrollScope(this, nodeIdx);
    }

    internal void EndScrollArea(int nodeIndex)
    {
        Layout.EndContainer();

        // Overlay scrollbar track & thumb if last frame showed overflow (uses cached ContentH vs FinalH via FloatValue)
        ref var node = ref Layout.GetNode(nodeIndex);
        uint wid = node.WidgetId;
        uint thumbId = wid ^ 0x9E3779B9u;

        if (HitTests.TryGetPreviousRect(wid, out var prevRect, out _))
        {
            ref var ws = ref States.GetOrCreate(wid, FrameIndex);
            float lastContentH = ws.FloatValue;
            if (lastContentH > prevRect.Height + 1f && prevRect.Height > 16f)
            {
                float maxScroll = lastContentH - prevRect.Height;
                float trackH = prevRect.Height - 8f;
                float thumbH = MathF.Max(24f, trackH * (prevRect.Height / lastContentH));
                float travel = MathF.Max(1f, trackH - thumbH);
                float thumbY = 4f + (ws.ScrollY / MathF.Max(1f, maxScroll)) * travel;

                var barStyle = BoxStyle.Default;
                barStyle.Position = PositionMode.Absolute;
                barStyle.OffsetX = prevRect.Width - 10f;
                barStyle.OffsetY = thumbY;
                barStyle.Width = 6f;
                barStyle.Height = thumbH;
                barStyle.CornerRadii = 3;

                CheckInteractiveState(thumbId, Rect.Empty, node.Style.ZLayer, focusable: false, out bool hovered, out bool active, out _, out _, recordHitTest: false);
                if (active)
                {
                    ws.ScrollY = Math.Clamp(ws.ScrollY + Input.PointerDelta.Y * (maxScroll / travel), 0f, maxScroll);
                    node.Style.ScrollY = ws.ScrollY;
                    RequestRedraw();
                }

                barStyle.Background = active ? Theme.Accent : (hovered ? Theme.TextSecondary : Theme.SurfaceBorder);

                // Temporarily append scrollbar thumb directly inside the viewport (at root or parent without scrolling it!)
                // Wait: putting it inside nodeIndex would scroll it by -ScrollY unless we offset by +ws.ScrollY or emit via PaintCmd!
                // Even cleaner: emit a deferred PaintCmd directly on nodeIndex at (prevRect.Width - 10f, thumbY)!
                Layout.AddPaintCmd(nodeIndex, new PaintCmd
                {
                    Type = PaintCmdType.RoundedRect,
                    X = prevRect.Width - 10f,
                    Y = thumbY,
                    W = 6f,
                    H = thumbH,
                    FillColor = barStyle.Background,
                    CornerRadii = 3,
                });
                float hitW = Input.IsTouchPointer ? 22f : 10f;
                HitTests.Record(new HitTestEntry
                {
                    WidgetId = thumbId,
                    Bounds = new Rect(prevRect.X + prevRect.Width - hitW - 2f, prevRect.Y + thumbY, hitW, thumbH),
                    ClipRect = new GpuClipRect(prevRect.X, prevRect.Y, prevRect.Right, prevRect.Bottom),
                    Layer = node.Style.ZLayer,
                    IsInteractive = true,
                    BlocksPointer = true,
                    Focusable = false,
                });
            }
        }
    }

    public static void ComputeVirtualListRange(
        int totalItems,
        float itemHeight,
        float scrollY,
        float viewportHeight,
        out int firstVisible,
        out int lastVisible,
        out float topSpacer,
        out float bottomSpacer)
    {
        if (totalItems <= 0 || itemHeight <= 0f)
        {
            firstVisible = 0;
            lastVisible = -1;
            topSpacer = 0f;
            bottomSpacer = 0f;
            return;
        }

        int first = Math.Clamp((int)MathF.Floor(scrollY / itemHeight) - 1, 0, totalItems - 1);
        int visibleCount = (int)MathF.Ceiling(viewportHeight / itemHeight) + 3;
        int last = Math.Clamp(first + visibleCount, first, totalItems - 1);

        firstVisible = first;
        lastVisible = last;
        topSpacer = first * itemHeight;
        bottomSpacer = Math.Max(0, totalItems - 1 - last) * itemHeight;
    }

    public float GetScrollY(string id)
    {
        uint wid = GetId(id);
        return States.TryGet(wid, out var s) ? s.ScrollY : 0f;
    }
}

using NetWasm.IMGUI.Layout;

namespace NetWasm.IMGUI.Context;

public sealed partial class ImGuiContext
{
    public LayoutEngine Layout { get; } = new();

    partial void OnBeginFrameCore()
    {
        SetLayoutActive(true);
        Layout.BeginFrame(Input.ViewportWidth, Input.ViewportHeight);
    }

    partial void OnEndFrameCore()
    {
        Layout.SolveAndEmit(DrawList, HitTests, States, Glyphs, Shaper, TextLayout, Input.Dpr);
        SetLayoutActive(false);
    }

    public LayoutScope Column(in BoxStyle style, uint widgetId = 0, bool isInteractive = false, bool blocksPointer = false)
    {
        var s = style;
        s.Direction = LayoutDirection.Column;
        int idx = Layout.BeginContainer(in s, widgetId, isInteractive, blocksPointer);
        return new LayoutScope(this, idx);
    }

    public LayoutScope Row(in BoxStyle style, uint widgetId = 0, bool isInteractive = false, bool blocksPointer = false)
    {
        var s = style;
        s.Direction = LayoutDirection.Row;
        int idx = Layout.BeginContainer(in s, widgetId, isInteractive, blocksPointer);
        return new LayoutScope(this, idx);
    }

    public LayoutScope Box(in BoxStyle style, uint widgetId = 0, bool isInteractive = false, bool blocksPointer = false)
    {
        int idx = Layout.BeginContainer(in style, widgetId, isInteractive, blocksPointer);
        return new LayoutScope(this, idx);
    }

    public void EndContainer() => Layout.EndContainer();

    public CanvasPainter Canvas(string id, in BoxStyle style, out Rect lastRect, bool isInteractive = false, bool focusable = false)
    {
        uint widgetId = GetId(id);
        HitTests.TryGetPreviousRect(widgetId, out lastRect, out _);
        var s = style;
        s.ClipContent = true;
        int idx = Layout.AddLeaf(in s, widgetId, isInteractive, blocksPointer: isInteractive, focusable: focusable);
        return new CanvasPainter(Layout, idx, lastRect);
    }
}

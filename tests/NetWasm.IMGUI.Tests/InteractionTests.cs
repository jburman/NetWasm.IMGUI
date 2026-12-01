using System;
using NetWasm.IMGUI.Context;
using NetWasm.IMGUI.Drawing;
using NetWasm.IMGUI.Input;
using Xunit;

namespace NetWasm.IMGUI.Tests;

public class InteractionTests
{
    [Fact]
    public void PushIdPreventsCollisionsAcrossRepeatedLabels()
    {
        var ids = new IdStack();
        ids.Reset();

        ids.PushId(0);
        uint id0 = ids.GetId("Item");
        ids.PopId();

        ids.PushId(1);
        uint id1 = ids.GetId("Item");
        ids.PopId();

        Assert.NotEqual(id0, id1);
    }

    [Fact]
    public void HitTestRespectsNestedClipRectRejection()
    {
        var cache = new HitTestCache();
        cache.BeginFrame();

        // Button visually at (150, 150, 100, 40), but clipped to (0, 0, 180, 180)
        cache.Record(new HitTestEntry
        {
            WidgetId = 101,
            Bounds = new Rect(150, 150, 100, 40),
            ClipRect = new GpuClipRect(0, 0, 180, 180),
            Layer = ZLayer.Content,
            IsInteractive = true,
            BlocksPointer = true,
            Focusable = true,
        });
        cache.BeginFrame();

        Assert.Equal(101u, cache.HitTest(new Vec2(165, 165)));
        // Inside bounds (210, 165) but outside clip (maxX=180) -> rejected!
        Assert.Equal(0u, cache.HitTest(new Vec2(210, 165)));
    }

    [Fact]
    public void PopupLayerBlocksClicksOnUnderlyingContent()
    {
        var cache = new HitTestCache();
        cache.BeginFrame();

        cache.Record(new HitTestEntry
        {
            WidgetId = 10,
            Bounds = new Rect(0, 0, 400, 400),
            ClipRect = new GpuClipRect(0, 0, 800, 600),
            Layer = ZLayer.Content,
            IsInteractive = true,
            BlocksPointer = true,
        });
        // Non-interactive popup panel overlapping (50, 50, 200, 200)
        cache.Record(new HitTestEntry
        {
            WidgetId = 20,
            Bounds = new Rect(50, 50, 200, 200),
            ClipRect = new GpuClipRect(0, 0, 800, 600),
            Layer = ZLayer.Popup,
            IsInteractive = false,
            BlocksPointer = true,
        });
        cache.BeginFrame();

        // Over popup panel -> blocked (returns 0, not underlying widget 10)
        Assert.Equal(0u, cache.HitTest(new Vec2(100, 100)));
        // Outside popup panel -> hits underlying widget 10
        Assert.Equal(10u, cache.HitTest(new Vec2(300, 300)));
    }

    [Fact]
    public void ActivePointerDragCapturesOutsideWidgetBounds()
    {
        var ctx = new ImGuiContext();
        ctx.Input.SetInitialViewport(800, 600, 1f);
        var bounds = new Rect(100, 100, 120, 30);
        uint id = 500u;

        // Frame 1: seed hit-test cache
        ctx.BeginFrame(ReadOnlySpan<InputEvent>.Empty, 0.016f);
        ctx.CheckInteractiveState(id, bounds, ZLayer.Content, true, out _, out _, out _, out _);
        ctx.EndFrame();

        // Frame 2: pointer down inside bounds
        Span<InputEvent> downEv = stackalloc InputEvent[1];
        downEv[0] = new InputEvent { Type = (uint)InputEventType.PointerDown, Code = (uint)MouseButton.Left, X = 120, Y = 115 };
        ctx.BeginFrame(downEv, 0.016f);
        ctx.CheckInteractiveState(id, bounds, ZLayer.Content, true, out _, out bool active2, out _, out _);
        Assert.True(active2);
        Assert.Equal(id, ctx.ActiveId);
        Assert.True(ctx.WantsPointerCapture);
        ctx.EndFrame();

        // Frame 3: drag far outside bounds (500, 500) -> ActiveId stays captured!
        Span<InputEvent> moveEv = stackalloc InputEvent[1];
        moveEv[0] = new InputEvent { Type = (uint)InputEventType.PointerMove, X = 500, Y = 500 };
        ctx.BeginFrame(moveEv, 0.016f);
        ctx.CheckInteractiveState(id, bounds, ZLayer.Content, true, out bool hovered3, out bool active3, out _, out _);
        Assert.False(hovered3);
        Assert.True(active3);
        Assert.Equal(id, ctx.ActiveId);
        ctx.EndFrame();

        // Frame 4: release outside -> ActiveId clears at EndFrame, clicked=false since released outside
        Span<InputEvent> upEv = stackalloc InputEvent[1];
        upEv[0] = new InputEvent { Type = (uint)InputEventType.PointerUp, Code = (uint)MouseButton.Left, X = 500, Y = 500 };
        ctx.BeginFrame(upEv, 0.016f);
        bool clicked4 = ctx.CheckInteractiveState(id, bounds, ZLayer.Content, true, out _, out _, out _, out _);
        Assert.False(clicked4);
        ctx.EndFrame();
        Assert.Equal(0u, ctx.ActiveId);
    }

    [Fact]
    public void TabAndShiftTabCycleFocusAcrossFocusableWidgets()
    {
        var ctx = new ImGuiContext();
        ctx.Input.SetInitialViewport(800, 600, 1f);

        void EmitWidgets()
        {
            ctx.CheckInteractiveState(10, new Rect(10, 10, 50, 20), ZLayer.Content, true, out _, out _, out _, out _);
            ctx.CheckInteractiveState(20, new Rect(10, 40, 50, 20), ZLayer.Content, true, out _, out _, out _, out _);
            ctx.CheckInteractiveState(30, new Rect(10, 70, 50, 20), ZLayer.Content, true, out _, out _, out _, out _);
        }

        // Seed 3 focusable widgets
        ctx.BeginFrame(ReadOnlySpan<InputEvent>.Empty, 0.016f);
        EmitWidgets();
        ctx.EndFrame();

        Span<InputEvent> tabEv = stackalloc InputEvent[2];
        tabEv[0] = new InputEvent { Type = (uint)InputEventType.KeyDown, Code = (uint)KeyCode.Tab };
        tabEv[1] = new InputEvent { Type = (uint)InputEventType.KeyUp, Code = (uint)KeyCode.Tab };

        ctx.BeginFrame(tabEv, 0.016f);
        EmitWidgets();
        Assert.Equal(10u, ctx.FocusedId);
        ctx.EndFrame();

        ctx.BeginFrame(tabEv, 0.016f);
        EmitWidgets();
        Assert.Equal(20u, ctx.FocusedId);
        ctx.EndFrame();

        tabEv[0] = new InputEvent { Type = (uint)InputEventType.KeyDown, Code = (uint)KeyCode.Tab, Modifiers = (uint)KeyModifiers.Shift };
        tabEv[1] = new InputEvent { Type = (uint)InputEventType.KeyUp, Code = (uint)KeyCode.Tab, Modifiers = (uint)KeyModifiers.Shift };
        ctx.BeginFrame(tabEv, 0.016f);
        EmitWidgets();
        Assert.Equal(10u, ctx.FocusedId);
        ctx.EndFrame();
    }

    [Fact]
    public void WidgetStateStorePrunesStaleEntries()
    {
        var store = new WidgetStateStore();
        ref var s1 = ref store.GetOrCreate(111u, currentFrame: 10);
        s1.FloatValue = 42f;
        ref var s2 = ref store.GetOrCreate(222u, currentFrame: 120);
        s2.FloatValue = 99f;

        store.PruneStale(currentFrame: 140, maxUnseenFrames: 120);

        Assert.False(store.TryGet(111u, out _));
        Assert.True(store.TryGet(222u, out var got2));
        Assert.Equal(99f, got2.FloatValue);
        Assert.Equal(1, store.Count);
    }

    [Fact]
    public void IdleFrameWithNoEventsLeavesNeedsRedrawFalse()
    {
        var ctx = new ImGuiContext();
        ctx.Input.SetInitialViewport(800, 600, 1f);
        ctx.BeginFrame(ReadOnlySpan<InputEvent>.Empty, 0.016f);
        ctx.EndFrame();
        Assert.False(ctx.NeedsRedraw);
    }
}

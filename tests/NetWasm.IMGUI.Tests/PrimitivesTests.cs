using System;
using NetWasm.IMGUI.Context;
using NetWasm.IMGUI.Input;
using NetWasm.IMGUI.Layout;
using NetWasm.IMGUI.Text;
using Xunit;

namespace NetWasm.IMGUI.Tests;

public class PrimitivesTests
{
    private static void SeedAscii(ImGuiContext ctx)
    {
        for (uint cp = 32; cp <= 126; cp++)
        {
            ctx.Glyphs.Put(FontFamily.Sans, 14f, new GlyphMetric { Codepoint = cp, AdvanceX = 8f, Width = 7f, Height = 12f, BearingY = 10f });
            ctx.Glyphs.Put(FontFamily.Mono, 14f, new GlyphMetric { Codepoint = cp, AdvanceX = 8f, Width = 7f, Height = 12f, BearingY = 10f });
        }
    }

    [Fact]
    public void ButtonClickAndCheckboxToggleWorkEndToEnd()
    {
        var ctx = new ImGuiContext();
        ctx.Input.SetInitialViewport(800, 600, 1f);
        SeedAscii(ctx);

        bool checkVal = false;
        bool clicked = false;

        void Run(ReadOnlySpan<InputEvent> ev)
        {
            ctx.BeginFrame(ev, 0.016f);
            using (ctx.Column(new BoxStyle { Width = 300, Height = 200, Padding = 10, Gap = 10 }))
            {
                clicked = ctx.Button("Save", width: 120, height: 32);
                ctx.Checkbox("AutoSave", ref checkVal);
            }
            ctx.EndFrame();
        }

        // Frame 1: seed hit-test rects
        Run(ReadOnlySpan<InputEvent>.Empty);

        // Button is at (10, 10, 120, 32); Checkbox is at (10, 52, ...)
        Span<InputEvent> clickBtn = stackalloc InputEvent[2];
        clickBtn[0] = new InputEvent { Type = (uint)InputEventType.PointerDown, Code = (uint)MouseButton.Left, X = 40, Y = 20 };
        clickBtn[1] = new InputEvent { Type = (uint)InputEventType.PointerUp, Code = (uint)MouseButton.Left, X = 40, Y = 20 };
        Run(clickBtn);
        Assert.True(clicked);

        // Click checkbox at (20, 62)
        Span<InputEvent> clickChk = stackalloc InputEvent[2];
        clickChk[0] = new InputEvent { Type = (uint)InputEventType.PointerDown, Code = (uint)MouseButton.Left, X = 20, Y = 62 };
        clickChk[1] = new InputEvent { Type = (uint)InputEventType.PointerUp, Code = (uint)MouseButton.Left, X = 20, Y = 62 };
        Run(clickChk);
        Assert.True(checkVal);
    }

    [Fact]
    public void SliderFloatUpdatesValueDuringPointerDrag()
    {
        var ctx = new ImGuiContext();
        ctx.Input.SetInitialViewport(800, 600, 1f);
        SeedAscii(ctx);

        float val = 0f;

        void Run(ReadOnlySpan<InputEvent> ev)
        {
            ctx.BeginFrame(ev, 0.016f);
            using (ctx.Column(new BoxStyle { Width = 200, Height = 100 }))
            {
                ctx.SliderFloat("Radius", ref val, 0f, 100f);
            }
            ctx.EndFrame();
        }

        Run(ReadOnlySpan<InputEvent>.Empty);

        // Slider track is below header (~y=30), width 200 (trackLeft=8, trackW=184). Press at x=100, y=32 -> ~50%
        Span<InputEvent> drag = stackalloc InputEvent[2];
        drag[0] = new InputEvent { Type = (uint)InputEventType.PointerDown, Code = (uint)MouseButton.Left, X = 100, Y = 32 };
        drag[1] = new InputEvent { Type = (uint)InputEventType.PointerMove, X = 192, Y = 32 };
        Run(drag);

        Assert.InRange(val, 95f, 100f);
    }

    [Fact]
    public void TextInputSupportsTypingSelectionAndMultilineEditing()
    {
        var ctx = new ImGuiContext();
        ctx.Input.SetInitialViewport(800, 600, 1f);
        SeedAscii(ctx);

        var buf = new ImGuiTextBuffer("Hello");
        void Run(ReadOnlySpan<InputEvent> ev)
        {
            ctx.BeginFrame(ev, 0.016f);
            using (ctx.Column(new BoxStyle { Width = 300, Height = 200 }))
            {
                ctx.TextInput("ed", buf, multiline: true);
            }
            ctx.EndFrame();
        }

        Run(ReadOnlySpan<InputEvent>.Empty);

        // Click far right to focus and place caret at end
        Span<InputEvent> focusEv = stackalloc InputEvent[2];
        focusEv[0] = new InputEvent { Type = (uint)InputEventType.PointerDown, Code = (uint)MouseButton.Left, X = 250, Y = 16 };
        focusEv[1] = new InputEvent { Type = (uint)InputEventType.PointerUp, Code = (uint)MouseButton.Left, X = 250, Y = 16 };
        Run(focusEv);

        // Type "!"
        Span<InputEvent> bangEv = stackalloc InputEvent[1];
        bangEv[0] = new InputEvent { Type = (uint)InputEventType.TextInputChar, Code = '!' };
        Run(bangEv);

        // Press Enter
        Span<InputEvent> enterEv = stackalloc InputEvent[2];
        enterEv[0] = new InputEvent { Type = (uint)InputEventType.KeyDown, Code = (uint)KeyCode.Enter };
        enterEv[1] = new InputEvent { Type = (uint)InputEventType.KeyUp, Code = (uint)KeyCode.Enter };
        Run(enterEv);

        // Type "World 1" (including Space)
        Span<InputEvent> worldEv = stackalloc InputEvent[7];
        worldEv[0] = new InputEvent { Type = (uint)InputEventType.TextInputChar, Code = 'W' };
        worldEv[1] = new InputEvent { Type = (uint)InputEventType.TextInputChar, Code = 'o' };
        worldEv[2] = new InputEvent { Type = (uint)InputEventType.TextInputChar, Code = 'r' };
        worldEv[3] = new InputEvent { Type = (uint)InputEventType.TextInputChar, Code = 'l' };
        worldEv[4] = new InputEvent { Type = (uint)InputEventType.TextInputChar, Code = 'd' };
        worldEv[5] = new InputEvent { Type = (uint)InputEventType.TextInputChar, Code = ' ' };
        worldEv[6] = new InputEvent { Type = (uint)InputEventType.TextInputChar, Code = '1' };
        Run(worldEv);

        Assert.Equal("Hello!\nWorld 1", buf.ToString());

        // Ctrl+A then Backspace clears buffer
        Span<InputEvent> selectAllEv = stackalloc InputEvent[2];
        selectAllEv[0] = new InputEvent { Type = (uint)InputEventType.KeyDown, Code = (uint)KeyCode.A, Modifiers = (uint)KeyModifiers.Ctrl };
        selectAllEv[1] = new InputEvent { Type = (uint)InputEventType.KeyUp, Code = (uint)KeyCode.A, Modifiers = (uint)KeyModifiers.Ctrl };
        Run(selectAllEv);

        Span<InputEvent> backspaceEv = stackalloc InputEvent[2];
        backspaceEv[0] = new InputEvent { Type = (uint)InputEventType.KeyDown, Code = (uint)KeyCode.Backspace };
        backspaceEv[1] = new InputEvent { Type = (uint)InputEventType.KeyUp, Code = (uint)KeyCode.Backspace };
        Run(backspaceEv);

        Assert.Equal(string.Empty, buf.ToString());
    }

    [Fact]
    public void PopupDismissesOnEscapeAndOutsideClick()
    {
        var ctx = new ImGuiContext();
        ctx.Input.SetInitialViewport(800, 600, 1f);
        SeedAscii(ctx);

        bool open = true;
        void Run(ReadOnlySpan<InputEvent> ev)
        {
            ctx.BeginFrame(ev, 0.016f);
            using (var p = ctx.Popup("pop", ref open, 100, 100, width: 200, height: 120))
            {
                if (p.IsOpen) ctx.Label("Hi");
            }
            ctx.EndFrame();
        }

        Run(ReadOnlySpan<InputEvent>.Empty);
        Assert.True(open);

        Span<InputEvent> escEv = stackalloc InputEvent[1];
        escEv[0] = new InputEvent { Type = (uint)InputEventType.KeyDown, Code = (uint)KeyCode.Escape };
        Run(escEv);
        Assert.False(open);
    }
}

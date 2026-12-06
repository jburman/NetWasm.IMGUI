using System;
using NetWasm.IMGUI.Drawing;
using NetWasm.IMGUI.Input;
using NetWasm.IMGUI.Layout;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.Context;

public sealed partial class ImGuiContext
{
    public LayoutScope Panel(in BoxStyle style, string? id = null, bool blocksPointer = true)
    {
        uint wid = id is not null ? GetId(id) : 0u;
        int idx = Layout.BeginContainer(in style, wid, isInteractive: false, blocksPointer: blocksPointer);
        return new LayoutScope(this, idx);
    }

    public void Label(
        string text,
        float fontSize = 0f,
        Color32? color = null,
        FontFamily family = FontFamily.Sans,
        TextAlign align = TextAlign.Left,
        bool wordWrap = false,
        bool ellipsis = false,
        SizeSpec? width = null,
        SizeSpec? height = null) =>
        Label(text.AsSpan(), fontSize, color, family, align, wordWrap, ellipsis, width, height);

    public void Label(
        ReadOnlySpan<char> text,
        float fontSize = 0f,
        Color32? color = null,
        FontFamily family = FontFamily.Sans,
        TextAlign align = TextAlign.Left,
        bool wordWrap = false,
        bool ellipsis = false,
        SizeSpec? width = null,
        SizeSpec? height = null)
    {
        float size = fontSize > 0f ? fontSize : Theme.DefaultFontSize;
        Color32 col = color ?? Theme.TextPrimary;
        var style = BoxStyle.Default;
        style.Width = width ?? (wordWrap ? SizeSpec.Grow() : SizeSpec.Fit());
        style.Height = height ?? SizeSpec.Fit();
        style.ClipContent = ellipsis;

        Layout.AddTextLeaf(
            in style,
            text,
            family,
            size,
            col,
            align,
            wordWrap: wordWrap,
            ellipsis: ellipsis,
            verticalCenter: false);
    }

    public bool Button(
        string label,
        SizeSpec? width = null,
        SizeSpec? height = null,
        bool primary = false,
        float fontSize = 0f,
        string? id = null) =>
        Button(label.AsSpan(), width, height, primary, fontSize, id);

    public bool Button(
        ReadOnlySpan<char> label,
        SizeSpec? width = null,
        SizeSpec? height = null,
        bool primary = false,
        float fontSize = 0f,
        string? id = null)
    {
        uint wid = id is not null ? GetId(id) : GetId(label);
        ZLayer layer = CurrentZLayer;
        CheckInteractiveState(wid, Rect.Empty, layer, focusable: true, out bool hovered, out bool active, out bool focused, out bool clicked, recordHitTest: false);

        if (hovered)
        {
            Cursor = CursorStyle.Pointer;
        }

        ref var ws = ref States.GetOrCreate(wid, FrameIndex);
        float targetHover = hovered ? 1f : 0f;
        if (MathF.Abs(ws.HoverT - targetHover) > 0.01f)
        {
            ws.HoverT += (targetHover - ws.HoverT) * Math.Clamp(DeltaTime * 16f, 0.25f, 1f);
            RequestRedraw();
        }
        else
        {
            ws.HoverT = targetHover;
        }

        Color32 baseBg = primary ? Theme.Accent : Theme.ControlBg;
        Color32 hoverBg = primary ? Theme.AccentHover : Theme.ControlHoverBg;
        Color32 activeBg = primary ? Theme.AccentActive : Theme.ControlActiveBg;
        Color32 bg = active ? activeBg : Color32.Lerp(baseBg, hoverBg, ws.HoverT);
        Color32 border = focused ? Theme.FocusRing : Theme.SurfaceBorder;
        Color32 textCol = primary ? Theme.TextOnAccent : Theme.TextPrimary;
        float size = fontSize > 0f ? fontSize : Theme.DefaultFontSize;

        var style = BoxStyle.Default;
        style.Width = width ?? SizeSpec.Fit(min: 64f);
        style.Height = height ?? SizeSpec.Fixed(32f);
        style.Padding = new EdgeInsets(12f, 6f);
        style.Background = bg;
        style.BorderColor = border;
        style.BorderWidth = focused ? 2f : 1f;
        style.CornerRadii = Theme.DefaultRadius;

        Layout.AddTextLeaf(
            in style,
            label,
            FontFamily.Sans,
            size,
            textCol,
            TextAlign.Center,
            wordWrap: false,
            ellipsis: true,
            verticalCenter: true,
            widgetId: wid,
            isInteractive: true,
            blocksPointer: true,
            focusable: true);

        return clicked;
    }

    public bool Checkbox(string label, ref bool value, float fontSize = 0f) =>
        Checkbox(label.AsSpan(), ref value, fontSize);

    public bool Checkbox(ReadOnlySpan<char> label, ref bool value, float fontSize = 0f)
    {
        uint wid = GetId(label);
        ZLayer layer = CurrentZLayer;
        bool clicked = CheckInteractiveState(wid, Rect.Empty, layer, focusable: true, out bool hovered, out bool active, out bool focused, out _, recordHitTest: false);
        if (clicked)
        {
            value = !value;
            RequestRedraw();
        }
        if (hovered)
        {
            Cursor = CursorStyle.Pointer;
        }

        float size = fontSize > 0f ? fontSize : Theme.DefaultFontSize;
        var rowStyle = BoxStyle.Default;
        rowStyle.Direction = LayoutDirection.Row;
        rowStyle.Width = SizeSpec.Fit();
        rowStyle.Height = SizeSpec.Fixed(26f);
        rowStyle.Gap = 8f;
        rowStyle.AlignCross = Align.Center;
        rowStyle.Padding = new EdgeInsets(2f, 2f);

        int rowIdx = Layout.BeginContainer(in rowStyle, wid, isInteractive: true, blocksPointer: true, focusable: true);

        // Box indicator
        var boxStyle = BoxStyle.Default;
        boxStyle.Width = SizeSpec.Fixed(18f);
        boxStyle.Height = SizeSpec.Fixed(18f);
        boxStyle.Background = value ? Theme.Accent : (hovered ? Theme.ControlHoverBg : Theme.ControlBg);
        boxStyle.BorderColor = focused ? Theme.FocusRing : (value ? Theme.Accent : Theme.SurfaceBorder);
        boxStyle.BorderWidth = focused ? 2f : 1f;
        boxStyle.CornerRadii = 4;

        int boxIdx = Layout.AddLeaf(in boxStyle);
        if (value)
        {
            // Crisp SDF checkmark lines
            Layout.AddPaintCmd(boxIdx, new PaintCmd
            {
                Type = PaintCmdType.Line,
                X = 4.2f, Y = 9.5f, W = 7.6f, H = 13.0f,
                FillColor = Theme.TextOnAccent,
                Param0 = 2.0f,
            });
            Layout.AddPaintCmd(boxIdx, new PaintCmd
            {
                Type = PaintCmdType.Line,
                X = 7.6f, Y = 13.0f, W = 13.8f, H = 5.2f,
                FillColor = Theme.TextOnAccent,
                Param0 = 2.0f,
            });
        }

        var textStyle = BoxStyle.Default;
        textStyle.Width = SizeSpec.Fit();
        textStyle.Height = SizeSpec.Fit();
        Layout.AddTextLeaf(in textStyle, label, FontFamily.Sans, size, Theme.TextPrimary);

        Layout.EndContainer();
        return clicked;
    }

    public bool SliderFloat(string label, ref float value, float min, float max, SizeSpec? width = null, float fontSize = 0f) =>
        SliderFloat(label.AsSpan(), ref value, min, max, width, fontSize);

    public bool SliderFloat(ReadOnlySpan<char> label, ref float value, float min, float max, SizeSpec? width = null, float fontSize = 0f)
    {
        uint wid = GetId(label);
        ZLayer layer = CurrentZLayer;
        CheckInteractiveState(wid, Rect.Empty, layer, focusable: true, out bool hovered, out bool active, out bool focused, out _, recordHitTest: false, activateOnEnterOrSpace: false);

        if (hovered || active)
        {
            Cursor = CursorStyle.ResizeEW;
        }

        bool changed = false;
        float range = MathF.Max(0.00001f, max - min);

        if (active && HitTests.TryGetPreviousRect(wid, out var prevRect, out _))
        {
            Input.ConsumedPointer = true;
            float trackLeft = prevRect.X + 8f;
            float trackW = MathF.Max(1f, prevRect.Width - 16f);
            float t = Math.Clamp((Input.PointerPos.X - trackLeft) / trackW, 0f, 1f);
            float next = min + t * range;
            if (MathF.Abs(next - value) > 0.0001f)
            {
                value = next;
                changed = true;
                RequestRedraw();
            }
        }
        else if (focused && !Input.ConsumedKey)
        {
            float step = range * (Input.HasShift ? 0.1f : 0.02f);
            if (Input.IsKeyPressed(KeyCode.Left, allowRepeat: true))
            {
                value = Math.Clamp(value - step, min, max);
                changed = true;
                Input.ConsumedKey = true;
                RequestRedraw();
            }
            else if (Input.IsKeyPressed(KeyCode.Right, allowRepeat: true))
            {
                value = Math.Clamp(value + step, min, max);
                changed = true;
                Input.ConsumedKey = true;
                RequestRedraw();
            }
        }

        float size = fontSize > 0f ? fontSize : Theme.DefaultFontSize;
        var colStyle = BoxStyle.Default;
        colStyle.Direction = LayoutDirection.Column;
        colStyle.Width = width ?? SizeSpec.Grow();
        colStyle.Height = SizeSpec.Fit();
        colStyle.Gap = 4f;

        Layout.BeginContainer(in colStyle);

        // Header row: label + formatted value
        var hdrStyle = BoxStyle.Default;
        hdrStyle.Direction = LayoutDirection.Row;
        hdrStyle.Width = SizeSpec.Grow();
        hdrStyle.Height = SizeSpec.Fit();
        hdrStyle.AlignMain = Align.SpaceBetween;
        Layout.BeginContainer(in hdrStyle);
        Label(label, size, Theme.TextSecondary);
        Label(FormatFloat(ReadOnlySpan<char>.Empty, value, "0.##"), size, Theme.TextPrimary, FontFamily.Mono);
        Layout.EndContainer();

        // Interactive track node
        float norm = Math.Clamp((value - min) / range, 0f, 1f);
        HitTests.TryGetPreviousRect(wid, out var lastTrackRect, out _);
        float trackWidthGuess = lastTrackRect.Width > 20f ? lastTrackRect.Width : 160f;
        float fillW = MathF.Max(8f, (trackWidthGuess - 16f) * norm);
        float thumbX = 8f + (trackWidthGuess - 16f) * norm;

        var trackStyle = BoxStyle.Default;
        trackStyle.Width = SizeSpec.Grow();
        trackStyle.Height = SizeSpec.Fixed(28f);
        int trackIdx = Layout.AddLeaf(in trackStyle, wid, isInteractive: true, blocksPointer: true, focusable: true);

        // Track background
        Layout.AddPaintCmd(trackIdx, new PaintCmd
        {
            Type = PaintCmdType.RoundedRect,
            X = 4f, Y = 11f, W = MathF.Max(8f, trackWidthGuess - 8f), H = 6f,
            FillColor = Theme.ControlBg,
            BorderColor = focused ? Theme.FocusRing : Theme.SurfaceBorder,
            BorderWidth = focused ? 1.5f : 1f,
            CornerRadii = 3,
        });
        // Active track fill
        Layout.AddPaintCmd(trackIdx, new PaintCmd
        {
            Type = PaintCmdType.RoundedRect,
            X = 4f, Y = 11f, W = fillW, H = 6f,
            FillColor = active ? Theme.AccentActive : Theme.Accent,
            CornerRadii = 3,
        });
        // Thumb circle
        Layout.AddPaintCmd(trackIdx, new PaintCmd
        {
            Type = PaintCmdType.Circle,
            X = thumbX, Y = 14f, W = active || hovered ? 9f : 7.5f,
            FillColor = Color32.White,
            BorderColor = active ? Theme.AccentActive : Theme.Accent,
            BorderWidth = 2f,
        });

        Layout.EndContainer();
        return changed;
    }

    public void Image(uint textureId, float width, float height, Color32? tint = null, CornerRadii radii = default, float u0 = 0f, float v0 = 0f, float u1 = 1f, float v1 = 1f)
    {
        var style = BoxStyle.Default;
        style.Width = SizeSpec.Fixed(width);
        style.Height = SizeSpec.Fixed(height);
        style.CornerRadii = radii;
        style.ImageTextureId = textureId;
        style.ImageTint = tint ?? Color32.White;
        style.ImageU0 = u0;
        style.ImageV0 = v0;
        style.ImageU1 = u1;
        style.ImageV1 = v1;
        Layout.AddLeaf(in style);
    }

    public void Spacer(float width = 0f, float height = 0f)
    {
        var style = BoxStyle.Default;
        style.Width = SizeSpec.Fixed(width);
        style.Height = SizeSpec.Fixed(height);
        Layout.AddLeaf(in style);
    }

    private ZLayer CurrentZLayer
    {
        get
        {
            int cur = Layout.CurrentContainerIndex;
            return cur >= 0 && cur < Layout.NodeCount ? Layout.GetNode(cur).Style.ZLayer : ZLayer.Content;
        }
    }
}

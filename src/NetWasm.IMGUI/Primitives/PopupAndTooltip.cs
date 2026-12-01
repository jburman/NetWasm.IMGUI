using System;
using NetWasm.IMGUI.Drawing;
using NetWasm.IMGUI.Input;
using NetWasm.IMGUI.Layout;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.Context;

public readonly ref struct PopupScope
{
    private readonly ImGuiContext _ctx;
    public bool IsOpen { get; }

    internal PopupScope(ImGuiContext ctx, bool isOpen)
    {
        _ctx = ctx;
        IsOpen = isOpen;
    }

    public void Dispose()
    {
        if (IsOpen)
        {
            _ctx.EndContainer();
        }
    }
}

public sealed partial class ImGuiContext
{
    public PopupScope Popup(
        string id,
        ref bool isOpen,
        float x,
        float y,
        SizeSpec? width = null,
        SizeSpec? height = null,
        float padding = 12f,
        float gap = 8f,
        bool backdropDim = false)
    {
        if (!isOpen) return new PopupScope(this, false);

        uint wid = GetId(id);
        uint openFrameId = wid ^ 0x517CC1B7u;
        ref var openState = ref States.GetOrCreate(openFrameId, FrameIndex);
        bool justOpened = !openState.BoolFlag;
        openState.BoolFlag = true;

        if (!justOpened)
        {
            if (Input.IsKeyPressed(KeyCode.Escape))
            {
                isOpen = false;
                openState.BoolFlag = false;
                Input.ConsumedKey = true;
                RequestRedraw();
                return new PopupScope(this, false);
            }

            if (Input.IsMousePressed(MouseButton.Left) &&
                HitTests.TryGetPreviousRect(wid, out var prevRect, out _) &&
                !prevRect.Contains(Input.PointerPos))
            {
                isOpen = false;
                openState.BoolFlag = false;
                RequestRedraw();
                return new PopupScope(this, false);
            }
        }

        if (backdropDim)
        {
            var dimStyle = BoxStyle.Default;
            dimStyle.Position = PositionMode.Absolute;
            dimStyle.OffsetX = 0f;
            dimStyle.OffsetY = 0f;
            dimStyle.Width = SizeSpec.Fixed(Input.ViewportWidth);
            dimStyle.Height = SizeSpec.Fixed(Input.ViewportHeight);
            dimStyle.Background = new Color32(0, 0, 0, 120);
            dimStyle.ZLayer = ZLayer.Popup;
            Layout.AddLeaf(in dimStyle, wid ^ 0x1337u, isInteractive: false, blocksPointer: true);
        }

        var style = BoxStyle.Default;
        style.Direction = LayoutDirection.Column;
        style.Position = PositionMode.Absolute;
        style.OffsetX = x;
        style.OffsetY = y;
        style.Width = width ?? SizeSpec.Fit(min: 180f, max: 460f);
        style.Height = height ?? SizeSpec.Fit();
        style.Padding = padding;
        style.Gap = gap;
        style.Background = Theme.SurfaceElevatedBg;
        style.BorderColor = Theme.SurfaceBorder;
        style.BorderWidth = 1f;
        style.CornerRadii = 8;
        style.ShadowBlur = 20f;
        style.ShadowColor = Theme.ShadowColor;
        style.ShadowOffset = new Vec2(0f, 8f);
        style.ZLayer = ZLayer.Popup;

        Layout.BeginContainer(in style, wid, isInteractive: false, blocksPointer: true);
        return new PopupScope(this, true);
    }

    public void Tooltip(string text) => Tooltip(text.AsSpan());

    public void Tooltip(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty) return;

        var style = BoxStyle.Default;
        style.Position = PositionMode.Absolute;
        style.OffsetX = Input.PointerPos.X + 14f;
        style.OffsetY = Input.PointerPos.Y + 18f;
        style.Width = SizeSpec.Fit(max: 320f);
        style.Height = SizeSpec.Fit();
        style.Padding = new EdgeInsets(10f, 6f);
        style.Background = Theme.SurfaceElevatedBg;
        style.BorderColor = Theme.SurfaceBorder;
        style.BorderWidth = 1f;
        style.CornerRadii = 6;
        style.ShadowBlur = 12f;
        style.ShadowColor = Theme.ShadowColor;
        style.ShadowOffset = new Vec2(0f, 4f);
        style.ZLayer = ZLayer.Tooltip;

        Layout.AddTextLeaf(
            in style,
            text,
            FontFamily.Sans,
            MathF.Max(12f, Theme.DefaultFontSize - 1f),
            Theme.TextPrimary,
            wordWrap: true);
    }
}

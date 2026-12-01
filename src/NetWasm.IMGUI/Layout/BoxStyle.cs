using NetWasm.IMGUI.Drawing;

namespace NetWasm.IMGUI.Layout;

public enum LayoutDirection : byte
{
    Column = 0,
    Row = 1,
}

public enum Align : byte
{
    Start = 0,
    Center = 1,
    End = 2,
    SpaceBetween = 3,
}

public enum PositionMode : byte
{
    Flow = 0,
    Absolute = 1,
}

public struct BoxStyle
{
    public LayoutDirection Direction;
    public SizeSpec Width;
    public SizeSpec Height;
    public EdgeInsets Padding;
    public float Gap;
    public Align AlignMain;
    public Align AlignCross;
    public Color32 Background;
    public Color32 BorderColor;
    public float BorderWidth;
    public CornerRadii CornerRadii;
    public float ShadowBlur;
    public Color32 ShadowColor;
    public Vec2 ShadowOffset;
    public bool ClipContent;
    public ZLayer ZLayer;
    public PositionMode Position;
    public float OffsetX;
    public float OffsetY;
    public bool IsScrollArea;
    public float ScrollX;
    public float ScrollY;
    public uint ImageTextureId;
    public Color32 ImageTint;
    public float ImageU0;
    public float ImageV0;
    public float ImageU1;
    public float ImageV1;

    public BoxStyle()
    {
        Direction = LayoutDirection.Column;
        Width = SizeSpec.Fit();
        Height = SizeSpec.Fit();
        ZLayer = ZLayer.Content;
        ImageU1 = 1f;
        ImageV1 = 1f;
    }

    public static BoxStyle Default => new();
}

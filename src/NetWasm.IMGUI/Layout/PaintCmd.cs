using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.Layout;

public enum PaintCmdType : byte
{
    RoundedRect = 0,
    DropShadow = 1,
    Line = 2,
    Circle = 3,
    Image = 4,
    Text = 5,
}

/// <summary>
/// Flat union struct for deferred custom drawing inside a layout node's solved bounds.
/// All coordinates are local to the owning node's FinalRect.Origin (zero closures/delegates).
/// </summary>
public struct PaintCmd
{
    public PaintCmdType Type;
    public int NextCmd;
    public float X;
    public float Y;
    public float W;
    public float H;
    public Color32 FillColor;
    public Color32 BorderColor;
    public CornerRadii CornerRadii;
    public float BorderWidth;
    public float BlurRadius;
    public float Param0;
    public uint TextureId;
    public float U0, V0, U1, V1;
    public int TextStart;
    public int TextLength;
    public FontFamily FontFamily;
    public float FontSize;
}

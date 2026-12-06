using NetWasm.IMGUI.Drawing;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.Layout;

public struct LayoutNode
{
    public int Parent;
    public int FirstChild;
    public int LastChild;
    public int NextSibling;

    public uint WidgetId;
    public bool IsInteractive;
    public bool BlocksPointer;
    public bool Focusable;
    public bool IsTextInput;

    public BoxStyle Style;

    // Text payload slice into LayoutEngine's pooled char[] arena
    public int TextStart;
    public int TextLength;
    public FontFamily FontFamily;
    public float FontSize;
    public Color32 TextColor;
    public TextAlign TextAlign;
    public bool WordWrap;
    public bool Ellipsis;
    public bool VerticalCenterText;

    // Solved wrapped lines slice into LayoutEngine's pooled WrappedLine[] arena
    public int WrappedLineStart;
    public int WrappedLineCount;

    // Linked list of deferred PaintCmds in LayoutEngine's pooled PaintCmd[] arena
    public int FirstPaintCmd;
    public int LastPaintCmd;

    // Intermediate & solved geometry
    public float MeasuredW;
    public float MeasuredH;
    public float FinalX;
    public float FinalY;
    public float FinalW;
    public float FinalH;
    public float ContentW;
    public float ContentH;
    public GpuClipRect FinalClipRect;

    public readonly Rect FinalRect => new(FinalX, FinalY, FinalW, FinalH);
}

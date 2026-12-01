namespace NetWasm.IMGUI.Context;

public struct ImGuiTheme
{
    public Color32 CanvasBg;
    public Color32 SurfaceBg;
    public Color32 SurfaceElevatedBg;
    public Color32 SurfaceBorder;
    public Color32 ControlBg;
    public Color32 ControlHoverBg;
    public Color32 ControlActiveBg;
    public Color32 Accent;
    public Color32 AccentHover;
    public Color32 AccentActive;
    public Color32 TextPrimary;
    public Color32 TextSecondary;
    public Color32 TextOnAccent;
    public Color32 FocusRing;
    public Color32 ShadowColor;
    public Color32 SelectionBg;
    public Color32 CaretColor;
    public float DefaultFontSize;
    public float DefaultRadius;

    public static ImGuiTheme Dark() => new()
    {
        CanvasBg = Color32.FromHex(0x0F1117),
        SurfaceBg = Color32.FromHex(0x161922),
        SurfaceElevatedBg = Color32.FromHex(0x1E222D),
        SurfaceBorder = Color32.FromHex(0x2D3343),
        ControlBg = Color32.FromHex(0x252A38),
        ControlHoverBg = Color32.FromHex(0x303749),
        ControlActiveBg = Color32.FromHex(0x1C202B),
        Accent = Color32.FromHex(0x3B82F6),
        AccentHover = Color32.FromHex(0x60A5FA),
        AccentActive = Color32.FromHex(0x2563EB),
        TextPrimary = Color32.FromHex(0xF1F5F9),
        TextSecondary = Color32.FromHex(0x94A3B8),
        TextOnAccent = Color32.White,
        FocusRing = Color32.FromHex(0x60A5FA),
        ShadowColor = new Color32(0, 0, 0, 120),
        SelectionBg = Color32.FromHex(0x3B82F6, 110),
        CaretColor = Color32.FromHex(0x93C5FD),
        DefaultFontSize = 14f,
        DefaultRadius = 6f,
    };

    public static ImGuiTheme Light() => new()
    {
        CanvasBg = Color32.FromHex(0xF1F5F9),
        SurfaceBg = Color32.FromHex(0xFFFFFF),
        SurfaceElevatedBg = Color32.FromHex(0xF8FAFC),
        SurfaceBorder = Color32.FromHex(0xCBD5E1),
        ControlBg = Color32.FromHex(0xE2E8F0),
        ControlHoverBg = Color32.FromHex(0xCBD5E1),
        ControlActiveBg = Color32.FromHex(0x94A3B8),
        Accent = Color32.FromHex(0x2563EB),
        AccentHover = Color32.FromHex(0x3B82F6),
        AccentActive = Color32.FromHex(0x1D4ED8),
        TextPrimary = Color32.FromHex(0x0F172A),
        TextSecondary = Color32.FromHex(0x475569),
        TextOnAccent = Color32.White,
        FocusRing = Color32.FromHex(0x2563EB),
        ShadowColor = new Color32(15, 23, 42, 48),
        SelectionBg = Color32.FromHex(0x3B82F6, 80),
        CaretColor = Color32.FromHex(0x1D4ED8),
        DefaultFontSize = 14f,
        DefaultRadius = 6f,
    };
}

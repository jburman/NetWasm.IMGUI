namespace NetWasm.IMGUI.Drawing;

/// <summary>Ordered UI draw &amp; hit-test layers merged back-to-front at EndFrame.</summary>
public enum ZLayer : byte
{
    Background = 0,
    Content = 1,
    Floating = 2,
    Popup = 3,
    Tooltip = 4,
}

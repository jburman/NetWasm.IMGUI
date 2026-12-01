using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using NetWasm.IMGUI.Browser.Host;
using NetWasm.IMGUI.Browser.Interop;
using NetWasm.IMGUI.Context;
using NetWasm.IMGUI.Drawing;
using NetWasm.IMGUI.Layout;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.Demo;

public static partial class DemoExports
{
    private static ImGuiBrowserHost? _host;
    private static bool _stressMode;
    private static bool _darkTheme = true;
    private static bool _wordWrap = true;
    private static bool _showShadows = true;
    private static bool _popupOpen;
    private static float _cornerRadius = 6f;
    private static float _fontSize = 14f;
    private static int _clickCount;
    private static float _fpsSmoothed = 60f;
    private static int _lastPrims;
    private static int _lastBatches;
    private static int _lastClips;
    private static bool _textureUploaded;

    private static readonly ImGuiTextBuffer _singleLineBuf = new("NetWasm + WebGPU IMGUI");
    private static readonly ImGuiTextBuffer _multilineBuf = new(
        "// Welcome to NetWasm.IMGUI!\n" +
        "// Three-pass Clay-style layout + single-flush WebGPU SDF renderer.\n" +
        "var frame = ui.BeginFrame();\n" +
        "ui.Label(\"Zero per-frame allocations!\");\n" +
        "ui.EndFrame();\n");

    [JSExport("start")]
    public static async Task<string> Start(string canvasSelector)
    {
        _host?.Dispose();
        _host = new ImGuiBrowserHost(RenderFrame);
        string res = await _host.StartAsync(canvasSelector);
        UploadProceduralTexture();
        return res;
    }

    [JSExport("stop")]
    public static void Stop()
    {
        if (_textureUploaded)
        {
            ImGuiInterop.DestroyImageTexture(1);
            _textureUploaded = false;
        }
        _host?.Dispose();
        _host = null;
    }

    private static void UploadProceduralTexture()
    {
        const int size = 64;
        byte[] rgba = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = (y * size + x) * 4;
                bool checker = ((x >> 3) ^ (y >> 3)) % 2 == 0;
                rgba[i + 0] = (byte)(checker ? (40 + x * 3) : 24);
                rgba[i + 1] = (byte)(checker ? (120 + y * 2) : 48);
                rgba[i + 2] = (byte)(checker ? 245 : 96);
                rgba[i + 3] = 255;
            }
        }
        ImGuiInterop.UploadImageTexture(1, rgba, size, size);
        _textureUploaded = true;
    }

    private static void RenderFrame(ImGuiContext ui)
    {
        if (ui.DeltaTime > 0.0001f)
        {
            float instFps = 1f / ui.DeltaTime;
            _fpsSmoothed = _fpsSmoothed * 0.9f + instFps * 0.1f;
        }

        var theme = _darkTheme ? ImGuiTheme.Dark() : ImGuiTheme.Light();
        theme.DefaultRadius = _cornerRadius;
        theme.DefaultFontSize = _fontSize;
        ui.Theme = theme;

        using (ui.Column(new BoxStyle
        {
            Width = SizeSpec.Grow(),
            Height = SizeSpec.Grow(),
            Padding = 10,
            Gap = 10,
            Background = theme.CanvasBg,
        }))
        {
            // Top Toolbar + Live HUD
            using (ui.Row(new BoxStyle
            {
                Width = SizeSpec.Grow(),
                Height = SizeSpec.Fit(),
                Padding = new EdgeInsets(12, 8),
                Gap = 8,
                AlignCross = Align.Center,
                AlignMain = Align.SpaceBetween,
                Background = theme.SurfaceBg,
                BorderColor = theme.SurfaceBorder,
                BorderWidth = 1f,
                CornerRadii = theme.DefaultRadius,
                ShadowBlur = _showShadows ? 10f : 0f,
                ShadowColor = theme.ShadowColor,
                ShadowOffset = new Vec2(0, 3),
            }))
            {
                using (ui.Row(new BoxStyle { Width = SizeSpec.Fit(), Height = SizeSpec.Fit(), Gap = 8, AlignCross = Align.Center }))
                {
                    ui.Label("NetWasm.IMGUI", 16f, theme.TextPrimary);
                    if (ui.Button("Showcase", primary: !_stressMode)) _stressMode = false;
                    if (ui.Button("2K Stress Test", primary: _stressMode)) _stressMode = true;
                    if (ui.Button(_darkTheme ? "Light Theme" : "Dark Theme")) _darkTheme = !_darkTheme;
                    if (ui.Button("Open Popup")) _popupOpen = true;
                    if (ui.HotId == ui.GetId("Open Popup"))
                    {
                        ui.Tooltip("Opens a ZLayer.Popup dialog (Escape or outside click dismisses)");
                    }
                }

                ui.ClearScratch();
                ui.AppendScratch((int)MathF.Round(_fpsSmoothed));
                ui.AppendScratch(" FPS | ");
                ui.AppendScratch(ui.DeltaTime * 1000f, "0.0");
                ui.AppendScratch(" ms | Prims: ");
                ui.AppendScratch(_lastPrims);
                ui.AppendScratch(" | Batches: ");
                ui.AppendScratch(_lastBatches);
                ui.AppendScratch(" | Clips: ");
                ui.AppendScratch(_lastClips);
                ui.AppendScratch(" | DPR: ");
                ui.AppendScratch(ui.Input.Dpr, "0.##");
                ui.Label(ui.ScratchSpan, 12f, theme.TextSecondary, FontFamily.Mono);
            }

            if (_stressMode)
            {
                RenderStressTest(ui);
                ui.RequestRedraw();
            }
            else
            {
                RenderShowcase(ui);
            }
        }

        if (_popupOpen)
        {
            float px = MathF.Max(20f, (ui.Input.ViewportWidth - 340f) * 0.5f);
            float py = MathF.Max(20f, (ui.Input.ViewportHeight - 200f) * 0.5f);
            using (var pop = ui.Popup("demo-popup", ref _popupOpen, px, py, width: 340, backdropDim: true))
            {
                if (pop.IsOpen)
                {
                    ui.Label("Inspector Settings Popup", 16f, theme.TextPrimary);
                    ui.Label("Rendered on ZLayer.Popup with analytical Gaussian drop shadow and pointer-blocking backdrop.", 13f, theme.TextSecondary, wordWrap: true);
                    ui.Checkbox("Enable Drop Shadows", ref _showShadows);
                    ui.Checkbox("Enable Word Wrap", ref _wordWrap);
                    using (ui.Row(new BoxStyle { Width = SizeSpec.Grow(), Height = SizeSpec.Fit(), AlignMain = Align.End, Gap = 8 }))
                    {
                        if (ui.Button("Close", primary: true)) _popupOpen = false;
                    }
                }
            }
        }

        _lastPrims = ui.DrawList.TotalPrimitiveCount;
        _lastBatches = Math.Max(1, ui.DrawList.MergedBatches.Length);
        _lastClips = ui.DrawList.Clips.RectCount;
    }

    private static void RenderShowcase(ImGuiContext ui)
    {
        var theme = ui.Theme;

        using (ui.Row(new BoxStyle { Width = SizeSpec.Grow(), Height = SizeSpec.Grow(), Gap = 10 }))
        {
            // Sidebar
            using (ui.Column(new BoxStyle
            {
                Width = 280,
                Height = SizeSpec.Grow(),
                Padding = 12,
                Gap = 10,
                Background = theme.SurfaceBg,
                BorderColor = theme.SurfaceBorder,
                BorderWidth = 1f,
                CornerRadii = theme.DefaultRadius,
                ShadowBlur = _showShadows ? 12f : 0f,
                ShadowColor = theme.ShadowColor,
                ShadowOffset = new Vec2(0, 4),
            }))
            {
                ui.Label("Controls & Styling", 15f, theme.TextPrimary);
                ui.SliderFloat("Corner Radius", ref _cornerRadius, 0f, 16f);
                ui.SliderFloat("Font Size", ref _fontSize, 12f, 20f);
                ui.Checkbox("Word Wrap", ref _wordWrap);
                ui.Checkbox("Drop Shadows", ref _showShadows);

                if (ui.Button(ui.FormatInt("Clicked ", _clickCount, " times"), width: SizeSpec.Grow(), primary: true))
                {
                    _clickCount++;
                }

                ui.Label("Single-Line TextInput", 13f, theme.TextSecondary);
                ui.TextInput("single-edit", _singleLineBuf, placeholder: "Type here...");

                ui.Label("Multi-Batch GPU Image", 13f, theme.TextSecondary);
                using (ui.Row(new BoxStyle { Width = SizeSpec.Grow(), Height = SizeSpec.Fit(), Gap = 10, AlignCross = Align.Center }))
                {
                    ui.Image(1u, 64f, 64f, radii: theme.DefaultRadius);
                    ui.Label("TextureId=1 splits DrawBatch cleanly in 1 flush.", 12f, theme.TextSecondary, wordWrap: true);
                }
            }

            // Right Main Panes: Wrapped Inspector + Multiline Editor + 1,000-row Virtualized List
            using (ui.Column(new BoxStyle { Width = SizeSpec.Grow(), Height = SizeSpec.Grow(), Gap = 10 }))
            {
                using (ui.Row(new BoxStyle { Width = SizeSpec.Grow(), Height = SizeSpec.Grow(1f), Gap = 10 }))
                {
                    // Wrapped Text Inspector
                    using (ui.Column(new BoxStyle
                    {
                        Width = SizeSpec.Grow(1f),
                        Height = SizeSpec.Grow(),
                        Padding = 12,
                        Gap = 8,
                        Background = theme.SurfaceBg,
                        BorderColor = theme.SurfaceBorder,
                        BorderWidth = 1f,
                        CornerRadii = theme.DefaultRadius,
                    }))
                    {
                        ui.Label("Wrapped Text Inspector", 15f, theme.TextPrimary);
                        using (ui.ScrollArea("wrapped-scroll", background: theme.SurfaceElevatedBg, borderColor: theme.SurfaceBorder, borderWidth: 1f, radii: theme.DefaultRadius, padding: 10))
                        {
                            ui.Label(
                                "NetWasm.IMGUI executes a three-pass Clay-style layout solver every frame with zero per-frame managed heap allocations. Pass 1 computes intrinsic horizontal sizes bottom-up. Pass 2 distributes Grow weights top-down and wraps multiline text to its exact solved container width. Pass 3 computes exact wrapped heights bottom-up, clamps scroll offsets, and emits flat 64-byte primitives into a single batched WebGPU flush call.",
                                wordWrap: _wordWrap);
                        }
                    }

                    // Multiline Code / Text Editor
                    using (ui.Column(new BoxStyle
                    {
                        Width = SizeSpec.Grow(1.2f),
                        Height = SizeSpec.Grow(),
                        Padding = 12,
                        Gap = 8,
                        Background = theme.SurfaceBg,
                        BorderColor = theme.SurfaceBorder,
                        BorderWidth = 1f,
                        CornerRadii = theme.DefaultRadius,
                    }))
                    {
                        ui.Label("Multiline TextInput (IME + Clipboard + Line Numbers)", 15f, theme.TextPrimary);
                        ui.TextInput("multi-edit", _multilineBuf, multiline: true, wordWrap: _wordWrap, showLineNumbers: true);
                    }
                }

                // Bottom 1,000-row Virtualized List
                using (ui.Column(new BoxStyle
                {
                    Width = SizeSpec.Grow(),
                    Height = 200,
                    Padding = 10,
                    Gap = 6,
                    Background = theme.SurfaceBg,
                    BorderColor = theme.SurfaceBorder,
                    BorderWidth = 1f,
                    CornerRadii = theme.DefaultRadius,
                }))
                {
                    ui.Label("1,000-Row Virtualized List (O(visible) layout & primitives)", 14f, theme.TextPrimary);
                    float scrollY = ui.GetScrollY("virt-list");
                    using (ui.ScrollArea("virt-list", padding: 4, gap: 0, background: theme.SurfaceElevatedBg, borderColor: theme.SurfaceBorder, borderWidth: 1f, radii: 4))
                    {
                        const int total = 1000;
                        const float rowH = 26f;
                        ImGuiContext.ComputeVirtualListRange(total, rowH, scrollY, 160f, out int first, out int last, out float topSp, out float botSp);
                        if (topSp > 0f) ui.Spacer(height: topSp);
                        for (int i = first; i <= last; i++)
                        {
                            ui.PushId(i);
                            using (ui.Row(new BoxStyle
                            {
                                Width = SizeSpec.Grow(),
                                Height = rowH,
                                Padding = new EdgeInsets(8, 2),
                                AlignCross = Align.Center,
                                AlignMain = Align.SpaceBetween,
                                Background = (i & 1) == 0 ? Color32.Transparent : theme.ControlBg.WithAlpha(60),
                            }))
                            {
                                ui.Label(ui.FormatInt("Row #", i), 13f, theme.TextPrimary, FontFamily.Mono);
                                ui.Label(ui.FormatInt("Item ID ", i * 17), 12f, theme.TextSecondary, FontFamily.Mono);
                            }
                            ui.PopId();
                        }
                        if (botSp > 0f) ui.Spacer(height: botSp);
                    }
                }
            }
        }
    }

    private static void RenderStressTest(ImGuiContext ui)
    {
        var theme = ui.Theme;
        using (var canvas = ui.Canvas("stress-canvas", new BoxStyle
        {
            Width = SizeSpec.Grow(),
            Height = SizeSpec.Grow(),
            Background = theme.SurfaceBg,
            BorderColor = theme.SurfaceBorder,
            BorderWidth = 1f,
            CornerRadii = theme.DefaultRadius,
        }, out var rect))
        {
            float w = rect.Width > 20f ? rect.Width : 800f;
            float h = rect.Height > 20f ? rect.Height : 500f;
            float t = (float)ui.TotalTime;

            // 2,000 animated primitives: rounded rects with borders, shadows, circles, and lines
            for (int i = 0; i < 1600; i++)
            {
                float fx = ((i * 73) % 997) / 997f;
                float fy = ((i * 193) % 991) / 991f;
                float x = 12f + fx * (w - 52f) + MathF.Sin(t * 1.7f + i * 0.11f) * 14f;
                float y = 12f + fy * (h - 36f) + MathF.Cos(t * 1.3f + i * 0.07f) * 12f;
                byte r = (byte)(90 + (i * 17) % 165);
                byte g = (byte)(110 + (i * 31) % 145);
                byte b = (byte)(150 + (i * 47) % 105);
                if ((i & 7) == 0)
                {
                    canvas.DropShadow(new Rect(x, y, 28f, 18f), new Color32(0, 0, 0, 90), 8f, 5);
                }
                canvas.RoundedRect(new Rect(x, y, 28f, 18f), new Color32(r, g, b, 210), 5, Color32.White.WithAlpha(80), 1f);
            }

            for (int i = 0; i < 200; i++)
            {
                float cx = w * 0.5f + MathF.Cos(t + i * 0.25f) * (w * 0.35f);
                float cy = h * 0.5f + MathF.Sin(t * 1.4f + i * 0.19f) * (h * 0.35f);
                canvas.Circle(new Vec2(cx, cy), 6f + (i % 5), Color32.Cyan.WithAlpha(180), Color32.White, 1f);
            }

            for (int i = 0; i < 200; i++)
            {
                float x0 = 20f + ((i * 43) % (int)MathF.Max(40f, w - 40f));
                float y0 = 20f + ((i * 89) % (int)MathF.Max(40f, h - 40f));
                float x1 = x0 + MathF.Cos(t * 2f + i) * 32f;
                float y1 = y0 + MathF.Sin(t * 2f + i) * 32f;
                canvas.Line(new Vec2(x0, y0), new Vec2(x1, y1), Color32.Yellow.WithAlpha(200), 2f);
            }
        }
    }
}

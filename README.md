# NetWasm.IMGUI

**A WebGPU-backed Immediate Mode UI primitives library for C# compiled to standalone WebAssembly via [NetWasm](https://github.com/zion-sati/NetWasm).**

**[Try the Live Online Samples](https://ambitious-mud-0ec34900f.8.azurestaticapps.net/)** — Showcase & 2K Stress Test · Notepad Clone · Space Invaders · Laser Hockey · DoomSharp

`NetWasm.IMGUI` provides the rendering, three-pass flex layout, DPR-aware text shaping/atlas, input handling, and interactive primitives needed to build 60–120 FPS tool-grade UIs, editors, and games in pure C# with zero external JavaScript build tools.

---

## Highlights

- **Single-Flush WebGPU SDF Renderer:** All rounded boxes, inset borders, analytical Gaussian drop shadows, capsules/lines, circles/rings, glyphs, and textures are packed into flat 64-byte `DrawPrimitive` structs and submitted in **one** zero-copy `[JSImport]` call per frame via `ReadOnlySpan<byte>` (`u8-view`).
- **Zero Per-Frame Managed Allocations:** Pooled `LayoutNode[]`, `DrawPrimitive[]`, `PaintCmd[]`, `WrappedLine[]`, and open-addressed `WidgetStateStore` / `GlyphCache` arenas yield **0 bytes** of steady-state managed heap allocations per frame.
- **Three-Pass Clay-Style Flex Layout:** Supports nested `Row`/`Column`, `Fixed`/`Fit`/`Grow(weight)`/`Percent` sizing, `Padding`, `Gap`, `AlignMain`/`AlignCross`, `Absolute` positioning, clipped `ScrollArea`s, and exact wrapped multiline text height calculation with zero 1-frame visual lag.
- **DPR-Aware Text & Dynamic Glyph Atlas:** Physical-pixel Canvas2D rasterization into a shelf-packed `2048×2048` (auto-growing to `4096×4096`) `r8unorm` GPU texture, ASCII pre-warming, on-demand Unicode batching, and automatic invalidation on `devicePixelRatio` changes or `device.lost`.
- **Zero External JS Dependencies:** The browser shim ([`netwasm.imgui.mjs`](src/NetWasm.IMGUI.Browser/wwwroot/netwasm.imgui.mjs)) is a single self-contained ES module with the WGSL uber-shader embedded—no Vite, Webpack, Node bundler, or runtime `fetch()` for shaders. Includes a built-in **Software Canvas2D fallback** if WebGPU is unavailable or blocklisted.
- **On-Demand Redraw & Headless Testability:** Idles at ~0% CPU/GPU when static (`NeedsRedraw` drives `requestAnimationFrame`), and keeps the core UI/layout/text library on pure `net10.0` for fast `dotnet test` execution without a browser.

---

## Sample Applications

Live host: **https://ambitious-mud-0ec34900f.8.azurestaticapps.net/**

| Sample | Live Demo | Release `.wasm` | Highlights | Run Locally |
| --- | --- | ---: | --- | --- |
| [**Showcase & 2K Stress Test**](samples/NetWasm.IMGUI.Demo) | [Launch](https://ambitious-mud-0ec34900f.8.azurestaticapps.net/demo/) | 273 KB | Multi-pane editor, live theme/radius/font sliders, procedural `Image` batch split, 1,000-row virtualized list, `Popup` & `Tooltip`, 2,000-primitive animated stress test | `dotnet run --project samples/NetWasm.IMGUI.Demo` |
| [**Notepad Clone**](samples/NetWasm.IMGUI.Notepad) | [Launch](https://ambitious-mud-0ec34900f.8.azurestaticapps.net/notepad/) | 226 KB | Monospace multiline editor with line numbers, word wrap, bounded Undo/Redo (`Ctrl+Z`/`Ctrl+Y`), Find & Replace (`Ctrl+F`), local file Open/Save, unsaved-changes confirmation popup | `dotnet run --project samples/NetWasm.IMGUI.Notepad` |
| [**Space Invaders**](samples/NetWasm.IMGUI.SpaceInvaders) | [Launch](https://ambitious-mud-0ec34900f.8.azurestaticapps.net/space-invaders/) | 186 KB | 60 FPS arcade game with 5×11 animated alien formation, Mystery UFO, 4 destructible pixel-grid shields, particle bursts, procedural badge texture, and HUD/pause overlays | `dotnet run --project samples/NetWasm.IMGUI.SpaceInvaders` |
| [**Laser Hockey**](samples/NetWasm.IMGUI.LaserHockey) | [Launch](https://ambitious-mud-0ec34900f.8.azurestaticapps.net/laser-hockey/) | 269 KB | Mobile-first vertical neon air hockey showcasing touch-drag controls, touch sliders, phone keyboard player tag input, 6× sub-stepped physics, spark bursts, and a PC AI opponent | `dotnet run --project samples/NetWasm.IMGUI.LaserHockey` |
| [**DoomSharp**](samples/NetWasm.IMGUI.DoomSharp) | [Launch](https://ambitious-mud-0ec34900f.8.azurestaticapps.net/doomsharp/) | 3.8 MB (`-O3`) | Pure C# Doom engine running Freedoom (`freedoom1.wad`) with live FPS & frame-time HUD, `640×400`/`480×300`/`320×200` resolution toggle, 35 Hz render-on-tick pacing, WebAudio SFX/music, pointer-lock mouse look, and `localStorage` saves | `dotnet run --project samples/NetWasm.IMGUI.DoomSharp` |

---

## Quick Example

```csharp
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using NetWasm.IMGUI;
using NetWasm.IMGUI.Browser.Host;
using NetWasm.IMGUI.Context;
using NetWasm.IMGUI.Layout;

public static partial class AppExports
{
    private static ImGuiBrowserHost? _host;
    private static float _cornerRadius = 6f;
    private static bool _darkTheme = true;

    [JSExport("start")]
    public static Task<string> Start(string canvasSelector)
    {
        _host = new ImGuiBrowserHost(RenderFrame);
        return _host.StartAsync(canvasSelector);
    }

    [JSExport("stop")]
    public static void Stop() => _host?.Dispose();

    private static void RenderFrame(ImGuiContext ui)
    {
        ui.Theme = _darkTheme ? ImGuiTheme.Dark() : ImGuiTheme.Light();

        using (ui.Column(new BoxStyle
        {
            Width = SizeSpec.Grow(),
            Height = SizeSpec.Grow(),
            Padding = 16,
            Gap = 10,
            Background = ui.Theme.CanvasBg,
        }))
        {
            ui.Label("Inspector", fontSize: 18f);

            using (ui.Row(new BoxStyle { Width = SizeSpec.Grow(), Height = SizeSpec.Fit(), Gap = 8, AlignCross = Align.Center }))
            {
                if (ui.Button("Toggle Theme", primary: true))
                {
                    _darkTheme = !_darkTheme;
                }
                ui.SliderFloat("Radius", ref _cornerRadius, 0f, 16f);
            }

            using (ui.ScrollArea("items", padding: 8, background: ui.Theme.SurfaceBg, borderColor: ui.Theme.SurfaceBorder, borderWidth: 1f, radii: _cornerRadius))
            {
                for (int i = 0; i < 100; i++)
                {
                    ui.PushId(i);
                    ui.Label(ui.FormatInt("Row #", i));
                    ui.PopId();
                }
            }
        }
    }
}
```

---

## Repository Layout

```text
NetWasm.IMGUI/
├── global.json                              # Pins .NET SDK roll-forward + NetWasm.Sdk 0.16.0
├── Directory.Build.props                    # Shared C# & package settings
├── NetWasm.IMGUI.slnx                       # Solution file
├── docs/
│   ├── design.md                            # Complete architecture & phased design spec
│   └── interop-abi.md                       # Verified zero-copy Span<byte> ABI & module lifecycle
├── src/
│   ├── NetWasm.IMGUI/                       # Pure core library (net10.0, PackageId: NwImGui)
│   │   ├── Math/                            # Vec2, Rect, Color32, CornerRadii, EdgeInsets
│   │   ├── Drawing/                         # DrawPrimitive (64B), DrawBatch (16B), GpuClipRect (16B), DrawList, ClipStack
│   │   ├── Input/                           # InputEvent (24B), InputState, KeyCode, CursorStyle
│   │   ├── Context/                         # ImGuiContext, IdStack, WidgetStateStore, HitTestCache, ImGuiTheme
│   │   ├── Text/                            # GlyphCache, GlyphMetric (40B), ITextShaper, TextLayout, ImGuiTextBuffer
│   │   ├── Layout/                          # 3-pass LayoutEngine, SizeSpec, BoxStyle, PaintCmd, LayoutScope, CanvasPainter
│   │   └── Primitives/                      # Panel, Label, Button, Checkbox, SliderFloat, ScrollArea, TextInput, Popup, Tooltip
│   └── NetWasm.IMGUI.Browser/               # WebGPU browser host (net10.0-netwasm, PackageId: NwImGui.Browser)
│       ├── Interop/                         # [JSImport] bindings for nwimgui.host
│       ├── Host/                            # ImGuiBrowserHost (frame loop, glyph sync, clipboard/IME)
│       ├── wwwroot/netwasm.imgui.mjs        # Self-contained ES module: WebGPU + WGSL shader, glyph atlas, input/IME, Canvas2D fallback
│       └── buildTransitive/                 # MSBuild targets registering netwasm.imgui.mjs
├── samples/
│   ├── NetWasm.IMGUI.Demo/                  # Showcase & 2,000-primitive stress test
│   ├── NetWasm.IMGUI.DoomSharp/             # DoomSharp port (Freedoom + live FPS counter)
│   ├── NetWasm.IMGUI.LaserHockey/           # Vertical neon Laser Hockey (mobile touch + PC AI)
│   ├── NetWasm.IMGUI.Notepad/               # Notepad clone
│   └── NetWasm.IMGUI.SpaceInvaders/         # Space Invaders game
└── tests/
    └── NetWasm.IMGUI.Tests/                 # 39 xUnit headless tests (ABI, layout, 0-alloc frame, text, touch, widgets, sample engines)
```

---

## Building, Testing & Packaging

### Prerequisites
- [.NET SDK 10.0.303 or newer](https://dotnet.microsoft.com/download/dotnet/10.0) (verified on `.NET 11.0.100`)
- `NetWasm.Sdk` `0.16.0` (restored automatically via `global.json`)

### Restore & Run Headless Tests

```bash
dotnet restore NetWasm.IMGUI.slnx
dotnet test tests/NetWasm.IMGUI.Tests/NetWasm.IMGUI.Tests.csproj --no-restore
```

### Run a Sample in Development

```bash
dotnet run --project samples/NetWasm.IMGUI.Demo
dotnet run --project samples/NetWasm.IMGUI.Notepad
dotnet run --project samples/NetWasm.IMGUI.SpaceInvaders
dotnet run --project samples/NetWasm.IMGUI.LaserHockey
dotnet run --project samples/NetWasm.IMGUI.DoomSharp
```

### Publish Static Sites (`Release` / `wasm-opt`)

> Most samples use `wasm-opt -Oz` for minimal download size; `NetWasm.IMGUI.DoomSharp` builds with `-O3` for maximum software rasterizer throughput.

```bash
dotnet publish samples/NetWasm.IMGUI.Demo/NetWasm.IMGUI.Demo.csproj -c Release -o dist/demo
dotnet publish samples/NetWasm.IMGUI.Notepad/NetWasm.IMGUI.Notepad.csproj -c Release -o dist/notepad
dotnet publish samples/NetWasm.IMGUI.SpaceInvaders/NetWasm.IMGUI.SpaceInvaders.csproj -c Release -o dist/space-invaders
dotnet publish samples/NetWasm.IMGUI.LaserHockey/NetWasm.IMGUI.LaserHockey.csproj -c Release -o dist/laser-hockey
dotnet publish samples/NetWasm.IMGUI.DoomSharp/NetWasm.IMGUI.DoomSharp.csproj -c Release -o dist/doomsharp
```

### Pack NuGet Packages

> Note: `NetWasm.*` NuGet IDs are reserved by the upstream NetWasm project, so the library packages publish as `NwImGui` and `NwImGui.Browser` while keeping `NetWasm.IMGUI.*` C# namespaces.

```bash
dotnet pack src/NetWasm.IMGUI/NetWasm.IMGUI.csproj -c Release
dotnet pack src/NetWasm.IMGUI.Browser/NetWasm.IMGUI.Browser.csproj -c Release
```

---

## Static Hosting Notes

- **HTTPS:** WebGPU requires a secure context (`https://` or `localhost`).
- **MIME Types:** Ensure your static host serves `.mjs` as `text/javascript`, `.wasm` as `application/wasm`, and `.wad` as `application/octet-stream` (for DoomSharp).
- **Caching:** Content-hashed `browser/netwasm.runtime.*.mjs` chunks can be cached long-term, while `browser/deployment.json`, `browser/*.wasm`, and `browser/netwasm.page.mjs` should revalidate (`Cache-Control: no-cache`) so deployments stay in sync with NetWasm's SHA-256 manifest verification.
- **No COOP/COEP Needed:** NetWasm runs single-threaded without `SharedArrayBuffer`, so no cross-origin isolation headers are required.
- **WebGPU Blocklist / Fallback:** If a browser disables hardware WebGPU via its GPU blocklist (`NO_ADAPTER`), `netwasm.imgui.mjs` probes default, low-power, and `forceFallbackAdapter` WebGPU adapters and offers a one-click **Software Canvas2D Fallback** renderer.

---

## Documentation

- [Design & Implementation Specification](docs/design.md)
- [Interop ABI & Transport Specification](docs/interop-abi.md)

## License

MIT

Bundled DoomSharp engine source and Freedoom WAD assets under `samples/NetWasm.IMGUI.DoomSharp/` retain their respective licenses (`Engine/LICENSE-DoomSharp.txt` and `assets/freedoom/COPYING.txt`).

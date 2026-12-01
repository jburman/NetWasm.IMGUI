# `NetWasm.IMGUI` — Design & Implementation Specification (v2)

> **Purpose:** Complete engineering specification and phased build plan for `NetWasm.IMGUI`, a WebGPU-backed Immediate Mode UI primitives library targeting `zion-sati/NetWasm`. Hand this document directly to a coding agent.

---

## 1. Goals, Non-Goals & Architectural Invariants

`NetWasm.IMGUI` provides the rendering, layout, text, input, and interaction primitives required to build complex 60–120 FPS tool-grade UIs (editors, inspectors, dashboards, node graphs, debuggers) in C# compiled to WebAssembly via `NetWasm.Sdk`.

### Non-Negotiable Invariants

1. **Batched Single-Flush GPU Submission:** Never wrap granular WebGPU calls (`setPipeline`, `setScissorRect`, `draw`) in `[JSImport]`. C# packs all GPU primitives, clip rects, and batch spans into flat, 16-byte-aligned buffers and submits the entire frame in **one** JS call per frame.
2. **Zero Per-Frame Managed Allocations:** Steady-state frames (`BeginFrame` → UI calls → `EndFrame`) must perform zero heap allocations. All node arenas, draw buffers, clip stacks, and string-formatting scratch spaces must be pooled `struct` arrays or `Span<T>` buffers.
3. **Zero Runtime Reflection & Single-Threaded Execution:** `NetWasm` omits runtime reflection, `dynamic`, and managed threads. Use strictly static typing, compile-time layouts, and single-threaded execution.
4. **Headless-Testable Core:** Core layout, ID hashing, hit-testing, focus, text wrapping, and draw-list emission live in a pure `net10.0` library testable via `dotnet test` with zero browser dependency.
5. **Zero External JS Dependencies:** The browser shim is a single, self-contained ES module (`netwasm.imgui.mjs`) with the WGSL shader embedded—no Node.js, Vite, Webpack, or runtime shader `fetch()` required.

### Explicit Non-Goals (v1 Scope Boundary)

* No CSS parser, DOM mirroring/ARIA screen-reader tree, or SEO support.
* No WebGL2 fallback in v1 (surface a clean structured error when `!navigator.gpu`).
* No color emoji / complex bidirectional (RTL/Arabic/Indic) HarfBuzz shaping in v1 (architecture keeps text shaping isolated behind `ITextShaper` so a static-linked HarfBuzz backend can plug in later).
* No docking window manager or data-grid widget in v1 (provide the primitives those higher-level systems build upon).

---

## 2. Solution & Package Structure

> **NuGet Packaging Note:** `NetWasm.*` package IDs on nuget.org are reserved by the NetWasm project. Use `NetWasm.IMGUI` for C# namespaces and project names, and set an unreserved `<PackageId>` (e.g., `NwImGui` / `NwImGui.Browser`) if publishing publicly.

```text
NetWasm.IMGUI/
├── global.json                         # Pins .NET 10 SDK + NetWasm.Sdk (0.15.x)
├── Directory.Build.props               # LangVersion=latest, Nullable=enable, AllowUnsafeBlocks=true
├── src/
│   ├── NetWasm.IMGUI/                  # Pure core library (TargetFramework: net10.0)
│   │   ├── Math/                       # Vec2, Rect, Color32, CornerRadii, EdgeInsets (scalar structs)
│   │   ├── Context/                    # ImGuiContext, IdStack, WidgetStateStore, Focus/Capture, ZLayer
│   │   ├── Input/                      # InputState, InputEvent, KeyCode, MouseButton, CursorStyle
│   │   ├── Layout/                     # LayoutNode arena, SizeSpec, 3-pass Clay-style flex solver
│   │   ├── Drawing/                    # DrawList, DrawBatch, ClipStack, DrawPrimitive, GpuClipRect, PaintCmd
│   │   ├── Text/                       # GlyphCache, GlyphMetric, ITextShaper, TextLayout (wrap/caret)
│   │   └── Primitives/                 # Panel, Label, Button, Checkbox, SliderFloat, ScrollArea, TextInput, Popup, Tooltip
│   └── NetWasm.IMGUI.Browser/          # Browser WebGPU host (TargetFramework: net10.0-netwasm)
│       ├── Interop/                    # [JSImport] / [JSExport] bindings (extern methods)
│       ├── Host/                       # ImGuiBrowserHost (frame loop, dirty redraw, glyph sync, IME bridge)
│       ├── wwwroot/
│       │   └── netwasm.imgui.mjs       # Self-contained ES module: WebGPU renderer, embedded WGSL, DPR atlas, input ring buffer
│       └── buildTransitive/
│           └── NetWasm.IMGUI.Browser.targets  # Auto-publishes netwasm.imgui.mjs to consuming apps
├── samples/
│   └── NetWasm.IMGUI.Demo/             # net10.0-netwasm browser showcase + stress test
└── tests/
    └── NetWasm.IMGUI.Tests/            # xUnit / TUnit headless tests (net10.0)

```

---

## 3. Rendering Conventions (Coordinate System, Color Space, Blending)

Define these explicitly so C# and WGSL never drift out of sync:

* **Coordinate System:** Origin `(0, 0)` at top-left of canvas; `+X` right, `+Y` down; all public API coordinates, font sizes, and `DrawPrimitive` bounds are in **logical CSS pixels**. The shader multiplies by `dpr` internally where physical pixel snapping or `fwidth` is needed.
* **Color Packing (`Color32`):** Little-endian `uint` packed as `R | (G << 8) | (B << 16) | (A << 24)` (`0xAABBGGRR`, memory byte order `[R, G, B, A]`). This matches WGSL `unpack4x8unorm(packed)` directly (`x=R, y=G, z=B, w=A`) with zero swizzling.
* **Surface Format & Color Space:** Configure the WebGPU canvas with `format = navigator.gpu.getPreferredCanvasFormat()` (`bgra8unorm` or `rgba8unorm`, non-sRGB view) and `alphaMode: "premultiplied"`. UI colors stay in standard sRGB space end-to-end without double-gamma distortion.
* **Premultiplied Alpha Blending:**
* WebGPU pipeline blend state:
* `color: { srcFactor: "one", dstFactor: "one-minus-src-alpha", operation: "add" }`
* `alpha: { srcFactor: "one", dstFactor: "one-minus-src-alpha", operation: "add" }`


* Fragment shader premultiplies straight input colors before output: `return vec4<f32>(color.rgb * finalAlpha, finalAlpha);`.



---

## 4. Binary ABI & `NetWasm` Interop Architecture

All cross-boundary structs use `[StructLayout(LayoutKind.Sequential)]` with explicit 16-byte alignment for WGSL `storage` buffers. Verify sizes via unit tests (`Unsafe.SizeOf<T>()`).

### 4.1 `DrawPrimitive` (64 bytes = 4 × `vec4<f32>`)

```csharp
[StructLayout(LayoutKind.Sequential)]
public struct DrawPrimitive
{
    // vec4 0: Logical pixel bounds (for Line: X,Y = Point A; W,H = Point B)
    public float X, Y, W, H;

    // vec4 1: Normalized UVs (u0, v0, u1, v1) for Glyph / Image
    public float U0, V0, U1, V1;

    // vec4 2: Packed colors & metadata
    public uint FillColor;      // RGBA8 little-endian (unpack4x8unorm)
    public uint BorderColor;    // RGBA8 little-endian (unpack4x8unorm)
    public uint CornerRadii;    // 4 x byte: TL | (TR << 8) | (BR << 16) | (BL << 24)
    public uint FlagsAndClip;   // Bits 0..15: ClipRectIndex | Bits 16..23: PrimitiveType | Bits 24..31: Flags

    // vec4 3: Effect parameters
    public float BorderWidth;   // Stroke width in logical px (drawn inset from box edge)
    public float BlurRadius;    // DropShadow Gaussian sigma / softness in logical px
    public float Param0;        // Line thickness, or Circle inner radius (ring)
    public float Param1;        // Reserved (0f)
}

```

**`PrimitiveType` (8-bit):**

* `0 = RoundedRect` — SDF rounded box with optional inset border and anti-aliased edge.
* `1 = Glyph` — `r8unorm` atlas alpha sample tinted by `FillColor`.
* `2 = Image` — `rgba8unorm` user texture sample tinted by `FillColor`, optionally masked by `CornerRadii`.
* `3 = DropShadow` — Analytical SDF box shadow; **vertex shader expands quad outward by `ceil(BlurRadius * 3.0)**` so blur never clips at `(X, Y, W, H)`.
* `4 = Line` — Capsule SDF from `(X, Y)` to `(W, H)` with thickness `Param0`; **vertex shader computes AABB of both endpoints padded by `Param0 * 0.5 + 1.5**` so horizontal/vertical lines never collapse to zero width.
* `5 = Circle` — SDF circle/ring centered in `(X, Y, W, H)` with optional border.

### 4.2 `DrawBatch` (16 bytes)

Prevents invalid bindless texture indexing in WebGPU while keeping all non-image UI elements in a single draw call:

```csharp
[StructLayout(LayoutKind.Sequential)]
public struct DrawBatch
{
    public uint StartInstance;  // First index in DrawPrimitive[]
    public uint InstanceCount;  // Number of instances to draw
    public uint TextureId;      // 0 = Default (Glyph Atlas only); >0 = User texture handle bound to slot 1
    public uint Reserved;
}

```

*In `netwasm.imgui.mjs`, the render loop iterates `batches` (typically length 1), binds the bind group for `TextureId` if changed, and issues `pass.draw(6, batch.instanceCount, 0, batch.startInstance)`.*

### 4.3 `GpuClipRect` (16 bytes)

```csharp
[StructLayout(LayoutKind.Sequential)]
public struct GpuClipRect
{
    public float MinX, MinY, MaxX, MaxY; // Logical CSS pixels
}

```

### 4.4 `InputEvent` (24 bytes)

```csharp
[StructLayout(LayoutKind.Sequential)]
public struct InputEvent
{
    public uint Type;      // 1=PointerMove, 2=PointerDown, 3=PointerUp, 4=Wheel, 5=KeyDown, 6=KeyUp,
                           // 7=TextInputChar, 8=Resize, 9=DprChange, 10=ClipboardPaste, 11=ImeCommit, 12=FocusLost
    public uint Modifiers; // Bitmask: Shift=1, Ctrl=2, Alt=4, Meta=8, Repeat=16
    public uint Code;      // Mouse button, KeyCode enum, or UTF-32 codepoint
    public uint Extra;     // PointerId or payload length
    public float X;        // Pointer X, Wheel dX, or Viewport Width
    public float Y;        // Pointer Y, Wheel dY, or Viewport Height
}

```

### 4.5 `GlyphMetric` (40 bytes)

```csharp
[StructLayout(LayoutKind.Sequential)]
public struct GlyphMetric
{
    public uint Codepoint;
    public float U0, V0, U1, V1;      // Normalized atlas UV rect
    public float AdvanceX;            // Logical px
    public float BearingX, BearingY;  // Logical px offset from baseline
    public float Width, Height;       // Logical px quad dimensions
}

```

### 4.6 `NetWasm` Interop Strategy (Scalar Fast Path vs. Pooled Buffer Fallback)

In `NetWasm`, `[JSImport]` methods use `private static extern`, and synchronous imports with **all primitive scalar parameters** compile to direct WebAssembly calls with zero marshaling overhead.

* **Startup Lifecycle (JS-Driven Async Init):**
1. JS executes `await initWebGpu(canvas)` (handling `navigator.gpu.requestAdapter()`, `requestDevice()`, surface configuration, and pipeline compilation).
2. JS instantiates the `NetWasm` module (`await open(...)`) and calls C# `Initialize(viewportW, viewportH, dpr)`.
3. JS runs the frame loop, calling C# `StepFrame(...)` only when dirty or animating.


* **Hot-Path Data Transport (Verify in Phase 0):**
* **Option A — Zero-Copy Linear Memory (Preferred):** If the `NetWasm` 0.15.x browser host exposes the guest `WebAssembly.Memory` instance to host JS, C# allocates persistent unmanaged buffers (`NativeMemory.Alloc`) for `primitives`, `clipRects`, `batches`, `inputEvents`, and `glyphTransfer`, and exposes their base pointers + capacities once at startup. Per-frame `FlushFrame(int primPtr, int primCount, int clipPtr, int clipCount, int batchPtr, int batchCount, float vw, float vh, float dpr, int cursorStyle)` uses **only primitive scalars**. JS slices `new Uint8Array(wasmMemory.buffer, ptr, bytes)` right before `queue.writeBuffer` (re-reading `.buffer` every call in case `memory.grow` detached the prior `ArrayBuffer`).
* **Option B — Pre-Allocated Managed Array Fallback:** If the `NetWasm` JS host encapsulates `WebAssembly.Memory` without exposing it, reuse pre-allocated `byte[]` buffers on C# (never allocating per frame) and pass byte counts alongside the arrays. Verify which option the installed `NetWasm.Sdk` supports in Phase 0 and standardize on one transport before Phase 1.



---

## 5. Core Subsystems Specification

### 5.1 Context, ID Stack, Focus & Pointer Capture (`ImGuiContext`)

* **Hierarchical ID Stack:** FNV-1a 32-bit hash stack (`PushId(string)`, `PushId(int)`, `PopId()`). Every interactive widget computes `WidgetId = Hash(TopId, localKey)`.
* **State Store:** Open-addressed flat struct table (`WidgetId -> WidgetState`) storing scroll offsets, text caret/selection, hover/active animation `t`, and last-seen frame number. Prune entries unseen for more than 120 frames.
* **Interaction State Machine:**
* `HotId`: Topmost widget under pointer (subject to clip rects and Z-layers).
* `ActiveId`: Widget currently capturing pointer interaction (drag/press). When `ActiveId` becomes non-zero on `PointerDown`, JS calls `canvas.setPointerCapture(pointerId)` so dragging outside the canvas still delivers `PointerMove` and `PointerUp`.
* `FocusedId`: Keyboard-focused widget. Support `Tab` / `Shift+Tab` traversal across focusable widget IDs recorded during the frame, plus `Enter` / `Space` activation.


* **Dirty-Frame / On-Demand Redraw:** Expose `bool NeedsRedraw` returned from `StepFrame`. JS schedules another `requestAnimationFrame` only when `NeedsRedraw` is true (active animation, pending glyph upload, or `RequestRedraw()` called) or when a new DOM input/resize event arrives—avoiding idle GPU spin.

### 5.2 Three-Pass Clay-Style Layout Engine (`NetWasm.IMGUI.Layout`)

To support responsive flex containers (`Row`, `Column`, `Grow`, `Fit`) **and** accurate wrapped multiline text with zero per-frame allocations:

1. **Record Phase (During User UI Calls):**
* Each container/widget appends a flat `LayoutNode` struct to a pooled `LayoutNode[]` arena (parent index, first-child, next-sibling, sizing rules, padding, gap, alignment, Z-layer, built-in visual style, optional `TextSlice`, and optional `CustomPaintCmdIndex`).
* Interactive widgets query **last frame's** cached `(FinalRect, FinalClipRect)` for `WidgetId` to compute hover/click/drag immediately and return `bool` (e.g., `if (ui.Button("Save")) { ... }`).
* *Note:* Cached rects are used **only for hit-testing**; visual rendering always uses the **current frame's** solved rects, eliminating 1-frame visual lag.


2. **Solve Phase (Inside `EndFrame()`, 3 Linear Passes over `LayoutNode[]`):**
* **Pass 1 — Bottom-Up X Sizing:** Compute intrinsic/minimum/fit widths from leaves to roots (`Fixed`, `Fit`, `Percent` hints, unwrapped text width).
* **Pass 2 — Top-Down X Distribution & Text Wrapping:** Distribute remaining horizontal space among `Grow(weight)` siblings, clamp to `MinW`/`MaxW`, finalize every node's `FinalW`, and run `TextLayout.Wrap(...)` on text nodes using their now-exact width to determine line count and wrapped height.
* **Pass 3 — Bottom-Up Y Sizing → Top-Down Y Distribution & Positioning:** Compute exact `Fit` heights (including wrapped text), distribute `Grow` vertical space, apply `ScrollArea` offsets, and compute final screen-space `(FinalX, FinalY, FinalW, FinalH)`.


3. **Emit Phase (Inside `EndFrame()`):**
* Write `(WidgetId -> FinalRect, FinalClipRect)` into the hit-test cache (indexed by `ZLayer` so next frame hit-tests in reverse Z-order: `Tooltip` → `Popup` → `Floating` → `Content` → `Background`).
* Walk `LayoutNode[]` per `ZLayer` in pre-order: push/pop `ClipStack` for `ScrollArea`/clipped nodes, emit `DrawPrimitive`s for built-in node visuals (`DropShadow`, `RoundedRect`, `Label`, `Image`), and invoke deferred custom-paint commands (`PaintCmd` union structs—no delegate/closure allocations) with the node's finalized `Rect`.



### 5.3 DPR-Aware Text Pipeline & Dynamic Glyph Atlas

* **JS Atlas Manager (`netwasm.imgui.mjs`):**
* Allocates a `2048x2048` `r8unorm` WebGPU texture using a shelf-packing allocator (grows to `4096x4096` or flushes/resets cleanly if full).
* Rasterizes requested glyphs onto an offscreen Canvas2D at **physical pixel size** `Math.round(logicalFontSize * dpr)` with 2px padding per glyph to prevent bilinear bleed.
* Extracts the alpha channel into a scratch `Uint8Array`, uploads only the dirty sub-rectangle via `device.queue.writeTexture`, and returns logical-unit `GlyphMetric` structs (`metric / dpr`).
* **DPR Change Handling:** When `window.devicePixelRatio` changes, JS emits `InputEvent(DprChange)`, resets the atlas packer, and C# clears `GlyphCache` and re-warms ASCII `32..126` at the new physical scale.


* **C# Text Engine (`NetWasm.IMGUI.Text`):**
* Snaps glyph draw origins to physical pixel boundaries (`MathF.Round(x * dpr) / dpr`).
* Pre-warms printable ASCII (`32..126`) for the default UI font on startup so normal frames issue zero glyph requests.
* Batches any missing Unicode codepoints discovered during layout into a single `RequestGlyphs` call at end-of-frame and sets `NeedsRedraw = true` so glyphs render crisply on the very next frame.
* Provides `Measure`, `Wrap` (word + hard-break), `TruncateEllipsis`, and `HitTestCaret(x)` entirely in C#.



### 5.4 WebGPU Renderer & Embedded Uber-Shader (`netwasm.imgui.mjs`)

* **Embedded WGSL:** Store the WGSL shader source as a string constant inside `netwasm.imgui.mjs`—zero `fetch()` calls.
* **Vertex Shader Expansion:**
* Reads `primitives[instance_index]` and computes expanded quad corners for vertex `0..5`:
* `DropShadow`: pad quad by `ceil(BlurRadius * 3.0)` on all 4 sides.
* `Line`: compute AABB of `(X, Y)` and `(W, H)` padded by `Param0 * 0.5 + 1.5`.
* All others: pad by `1.0` logical px for clean anti-aliased edge falloff.




* **Fragment Shader:**
* Discards immediately if `fragLogicalPos` is outside `clipRects[clipIndex]`.
* Evaluates exact SDF per `PrimitiveType` (`sdRoundedBox`, `sdSegment`, `sdCircle`, analytical erf/Gaussian shadow approximation, or `atlasTexture` / `imageTexture` sample).
* Uses `fwidth(dist)` for resolution-independent 1px anti-aliasing and outputs premultiplied `vec4(rgb * a, a)`.


* **Buffer Growth & Device-Lost Resilience:**
* Auto-grow GPU `primitives` and `clipRects` storage buffers (2× growth factor) and rebuild bind groups whenever a frame exceeds current capacity.
* Listen to `device.lost`: automatically re-acquire adapter/device, recreate pipeline/buffers, reset glyph atlas, and notify C# to re-warm and redraw.



### 5.5 Reference Public API Ergonomics

Target a clean, zero-allocation `ref struct` scope pattern (or `Begin*`/`End*` pair) so downstream UI frameworks stay readable without lambda/closure allocations:

```csharp
using (ui.Column(new BoxStyle { Width = SizeSpec.Grow(), Height = SizeSpec.Grow(), Padding = 12, Gap = 8 }))
{
    ui.Label("Inspector", fontSize: 18, color: Color32.White);

    using (ui.Row(new BoxStyle { Gap = 8, AlignCross = Align.Center }))
    {
        if (ui.Button("Apply", width: SizeSpec.Fixed(100)))
            ApplyChanges();

        ui.SliderFloat("Radius", ref cornerRadius, 0f, 32f, width: SizeSpec.Grow());
    }

    using (ui.ScrollArea("Items", height: SizeSpec.Grow()))
    {
        for (int i = 0; i < 1000; i++)
        {
            ui.PushId(i);
            ui.Label($"Row {i}");
            ui.PopId();
        }
    }
}

```

*(Ensure scope structs like `LayoutScope` are `readonly ref struct` implementing `Dispose()` so C# `using` emits zero heap allocations.)*

### 5.6 Reference Primitives & IME/Clipboard Bridge

Build these 8 reference primitives in `NetWasm.IMGUI.Primitives`:

1. `Panel` / `Box` (background, rounded border, drop shadow, padding)
2. `Label` (single-line, word-wrapped, ellipsis truncation, alignment)
3. `Button` (hover/active/focus states, keyboard `Enter`/`Space`, click `bool`)
4. `Checkbox` (toggled state + focus ring)
5. `SliderFloat` (pointer-captured drag, click-to-jump, arrow-key nudge)
6. `ScrollArea` (wheel scrolling, inertia-free crisp clamping, clipped viewport, draggable thumb)
7. `TextInput` (caret positioning, Shift+Arrow selection, `Ctrl+A/C/V/X`, hidden DOM `<input>` bridge handling `compositionstart`/`compositionupdate`/`compositionend`, mobile virtual keyboard, and `paste` events)
8. `Popup` / `Tooltip` (`Popup`/`Tooltip` Z-layer rendering, viewport edge clamping, outside-click & `Escape` dismissal)

---

## 6. Phased Implementation Plan (For Coding Agent)

Execute phases sequentially. **Do not advance until the current phase's verification gate passes.**

### Phase 0: Toolchain, Interop Spike & Solution Bootstrap

1. Run `dotnet --info` and verify `NetWasm.Sdk` (0.15.x) restores cleanly via `global.json`.
2. Create the 4-project solution (`NetWasm.IMGUI` on `net10.0`, `NetWasm.IMGUI.Browser` and `NetWasm.IMGUI.Demo` on `net10.0-netwasm`, `NetWasm.IMGUI.Tests` on `net10.0`).
3. Configure `<NetWasmGarbageCollector>NetWasmGen</NetWasmGarbageCollector>` on the demo app.
4. **Interop Spike:** Verify in `NetWasm` 0.15.x whether the browser JS host exposes guest `WebAssembly.Memory` for Option A (zero-copy scalar `FlushFrame`) or requires Option B (pooled `byte[]` fallback). Document the verified transport in `docs/interop-abi.md` and lock it in.
5. Verify how `NetWasm.Sdk` copies `wwwroot/netwasm.imgui.mjs` into the published browser output so `buildTransitive/NetWasm.IMGUI.Browser.targets` is wired accurately.
6. **Verification Gate:** `dotnet test` passes, and `NetWasm.IMGUI.Demo` builds to `.wasm` and runs a round-trip JS ↔ C# call in the browser console.

### Phase 1: WebGPU Shim, Embedded Shader & Batched Rendering

1. Implement `Vec2`, `Rect`, `Color32` (verified `0xAABBGGRR` packing), `CornerRadii`, `EdgeInsets`, `DrawPrimitive` (64B), `DrawBatch` (16B), and `GpuClipRect` (16B). Add unit tests asserting exact `Unsafe.SizeOf<T>()` and byte layouts.
2. Implement pooled `DrawList`, `DrawBatch` builder, and `ClipStack` with zero per-frame allocations after warm-up.
3. Implement `netwasm.imgui.mjs` with async `initWebGpu(canvas)`, embedded `imgui.wgsl` (premultiplied alpha, vertex quad expansion for `DropShadow` & `Line`, clip-rect discard, SDF `RoundedRect`/`Circle`/`Line`/`DropShadow`), auto-growing storage buffers, `ResizeObserver` DPR sizing, and `device.lost` recovery.
4. Wire `NetWasm.IMGUI.Demo` to render 2,000 animated rounded rects with inset borders, soft drop shadows, lines, circles, and nested clip rects.
5. **Verification Gate:** Unit tests pass; Demo renders crisply at 100% and 150%/200% browser zoom with zero WebGPU validation warnings, zero shadow/line clipping artifacts, and 1 flush call per frame.

### Phase 2: Input Ring Buffer, Context, Z-Layers & Hit-Testing

1. Implement `InputEvent` ring buffer in `netwasm.imgui.mjs` capturing pointer, wheel, keyboard, resize, DPR, focus-loss, and `setPointerCapture` on pointer down. Apply `preventDefault()` selectively when the UI consumes wheel/Tab/Arrow/shortcut events.
2. Implement `ImGuiContext`, `IdStack` (FNV-1a), `WidgetStateStore` (with stale-entry pruning), `HotId`/`ActiveId`/`FocusedId`, `Tab` focus cycling, and dirty-frame `NeedsRedraw` tracking.
3. Implement Z-layer draw list merging (`Background` → `Tooltip`) and reverse-Z hit-testing against cached `(FinalRect, FinalClipRect)`.
4. Write headless unit tests covering: `PushId` collision prevention, nested clip-rect hit rejection, popup click-blocking, drag capture outside widget bounds, and `Tab` focus cycling.
5. **Verification Gate:** All unit tests pass; Demo shows interactive hover/active/focused boxes, draggable handles that keep tracking outside the canvas, and idle CPU/GPU dropping to ~0% when static.

### Phase 3: DPR-Aware Text Engine & Dynamic Glyph Atlas

1. Implement the physical-pixel Canvas2D → WebGPU `r8unorm` shelf-packed glyph atlas in `netwasm.imgui.mjs`, including DPR-change invalidation and atlas-full recovery.
2. Enable the `Glyph` branch in `imgui.wgsl` and bind the atlas texture + linear sampler.
3. Implement `GlyphCache`, `ITextShaper` (default Latin/Unicode codepoint shaper), and `TextLayout` (`Measure`, `Wrap`, `TruncateEllipsis`, `HitTestCaret`) with physical pixel snapping.
4. Pre-warm ASCII `32..126` on init; batch missing codepoints at end-of-frame and trigger `NeedsRedraw`.
5. **Verification Gate:** Unit tests verify wrapping, ellipsis truncation, and caret hit-testing; Demo renders crisp multi-size text at 100% and 200% DPR with live FPS/frame-time HUD.

### Phase 4: Three-Pass Flex Layout Engine, Deferred Paint & Scroll Containers

1. Implement the pooled `LayoutNode[]` arena, `readonly ref struct` layout scopes, `PaintCmd` deferred custom-draw arena, and the 3-pass solver (X-Fit → X-Grow + Text Wrap → Y-Fit & Arrange).
2. Wire `EndFrame()` to solve layout, populate next frame's hit-test cache, and emit `DrawPrimitive`s in pre-order per `ZLayer`.
3. Implement `ScrollArea` (clipped viewport, wheel scrolling, bounds clamping, draggable thumb, virtualized-list helper hook).
4. Write unit tests covering nested `Row`/`Column`, `Grow` weights, `Padding`/`Gap`, wrapped multiline text inside `Grow` containers, and scroll clamping.
5. **Verification Gate:** All layout unit tests pass; Demo renders a responsive multi-pane editor layout (toolbar + sidebar + scrollable wrapped-text inspector + custom-painted canvas area) with zero 1-frame visual lag on window resize.

### Phase 5: Reference Primitives, TextInput IME Bridge & Packaging

1. Implement `Panel`, `Label`, `Button`, `Checkbox`, `SliderFloat`, `ScrollArea`, `Popup`, and `Tooltip`.
2. Implement `TextInput` (caret blink, Shift+Arrow selection, `Ctrl+A/C/V/X`, double-click word select) wired to a hidden DOM `<input>` in `netwasm.imgui.mjs` for IME composition, clipboard paste, and mobile virtual keyboards.
3. Add `Image` primitive + `UploadImageTexture` helper in `netwasm.imgui.mjs` to validate multi-batch `DrawBatch` switching.
4. Finalize `buildTransitive/NetWasm.IMGUI.Browser.targets` and build a **Showcase & Stress-Test Demo** (1,000-row virtualized list, live styling sliders, nested popups/tooltips, editable text fields, live primitive/batch/allocation HUD).
5. **Verification Gate:** `dotnet pack -c Release` succeeds; Release build (`-O Oz`) runs smoothly for 5+ minutes of continuous interaction with flat linear memory usage and zero console errors.

---

## 7. Agent Guardrails & `NetWasm` Pitfalls

* **Use scalar math first:** Avoid `System.Runtime.Intrinsics` (`Vector128`) in `Vec2`/`Rect` layout math unless benchmarked on the installed `NetWasm.Sdk`, as some SIMD ops can compile slower than scalar code.
* **Explicitly zero `stackalloc`:** Never rely on implicit zero-initialization for `stackalloc` buffers in `unsafe` code; call `.Clear()` explicitly.
* **No closures or LINQ in frame loops:** Never allocate lambdas, `Action` delegates, `string` interpolations (use `DefaultInterpolatedStringHandler` / `Span<char>` formatters or `Utf8`), or LINQ iterators inside `BeginFrame`..`EndFrame`.
* **No `System.Reflection` or `dynamic`:** Avoid `Enum.GetNames`, `typeof(T).Name`, and reflection-based JSON/config binders.
* **Always re-acquire `wasmMemory.buffer`:** If using Option A linear memory views in JS, never cache a `Uint8Array` across frames—WASM `memory.grow()` detaches old `ArrayBuffer` instances.
* **Graceful WebGPU fallback message:** If `!navigator.gpu` or adapter creation returns `null`, `initWebGpu` must return a structured error code so the host can render a clean DOM fallback notice rather than throwing an uncaught exception.
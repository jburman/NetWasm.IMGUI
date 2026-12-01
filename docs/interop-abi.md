# `NetWasm.IMGUI` Interop ABI & Transport Specification

## Verified Zero-Copy Transport (`NetWasm.Sdk` 0.16.0)

`NetWasm` 0.16.0 natively lowers synchronous `[JSImport]` `Span<T>` and `ReadOnlySpan<T>` parameters of primitive numeric types (`byte`, `uint`, etc.) to `u8-view` / `u32-view` typed-array views (`Uint8Array` / `Uint32Array`) directly over Wasm linear memory, automatically refreshed on each invocation:

- Zero heap or unmanaged `NativeMemory` leaks.
- Immune to `WebAssembly.Memory.grow()` buffer detachment (NetWasm constructs a fresh typed-array view on every call).
- Zero data copying across the JS/Wasm boundary for frame primitive buffers, clip rects, batch lists, input ring buffers, glyph metrics, and texture uploads.

## Frame & Boundary Signatures (`nwimgui.host` module, backed by `netwasm.imgui.mjs`)

1. **`initWebGpu(canvasSelector)`** -> `Promise<string>`
   - Initializes WebGPU adapter/device/pipeline, `1x1` fallback texture, `r8unorm` shelf-packed glyph atlas, `ResizeObserver`, DPR watcher, input listeners, and hidden `<textarea>` IME bridge.
   - Returns structured JSON: `{"code":"OK","message":"..."}` or `{"code":"NO_WEBGPU"|"NO_ADAPTER"|"NO_CANVAS"|"INIT_ERROR","message":"..."}`.
2. **`flushFrame(primitives, primCount, clipRects, clipCount, batches, batchCount, vw, vh, dpr, cursorStyle, clearColor)`** -> `void`
   - `primitives`: `ReadOnlySpan<byte>` (`DrawPrimitive[]`, 64 bytes per item).
   - `clipRects`: `ReadOnlySpan<byte>` (`GpuClipRect[]`, 16 bytes per item).
   - `batches`: `ReadOnlySpan<byte>` (`DrawBatch[]`, 16 bytes per item).
   - Single JS call per frame; GPU storage buffers auto-grow by 2x when needed.
3. **`drainInputEvents(outEvents, maxEvents)`** -> `int`
   - `outEvents`: `Span<byte>` (`InputEvent[]`, 24 bytes per item).
   - Returns count of drained events; JS writes directly into `DataView(outEvents.buffer, outEvents.byteOffset, outEvents.byteLength)`.
4. **`requestGlyphs(fontFamily, fontSize, dpr, codepoints, outMetrics)`** -> `int`
   - `codepoints`: `ReadOnlySpan<uint>` (`uint[]`).
   - `outMetrics`: `Span<byte>` (`GlyphMetric[]`, 40 bytes per item).
   - Returns count of rasterized glyphs (negative if the glyph atlas had to reset/grow and C# should clear its `GlyphCache`).
5. **`uploadImageTexture(textureId, rgba, width, height)`** / **`destroyImageTexture(textureId)`**
   - `rgba`: `ReadOnlySpan<byte>` (`RGBA8`, `width * height * 4` bytes).

## Binary Struct Layouts (Little-Endian, 16-Byte Aligned GPU Buffers)

| Struct | Size (Bytes) | Alignment / Notes |
| --- | ---: | --- |
| `DrawPrimitive` | 64 | `4 × vec4<f32>` in WGSL `storage` buffer |
| `DrawBatch` | 16 | `StartInstance`, `InstanceCount`, `TextureId`, `Reserved` |
| `GpuClipRect` | 16 | `MinX`, `MinY`, `MaxX`, `MaxY` (logical CSS px) |
| `InputEvent` | 24 | `Type`, `Modifiers`, `Code`, `Extra`, `X`, `Y` |
| `GlyphMetric` | 40 | `Codepoint`, `U0..V1`, `AdvanceX`, `BearingX`, `BearingY`, `Width`, `Height` |

## Single-Instance Module Rule

`NetWasm.IMGUI.Browser` registers `wwwroot/netwasm.imgui.mjs` via `buildTransitive/NetWasm.IMGUI.Browser.targets` as `<NetWasmJavaScriptModule Module="nwimgui.host" />`. Consuming applications must **not** separately `import "./netwasm.imgui.mjs"` in `app.mjs`; they only import `{ open }` from `./browser/<AssemblyName>.mjs` so C# and the browser share the exact single bundled module instance.

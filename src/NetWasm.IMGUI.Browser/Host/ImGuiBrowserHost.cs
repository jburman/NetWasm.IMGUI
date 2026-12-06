using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using NetWasm.IMGUI.Browser.Interop;
using NetWasm.IMGUI.Context;
using NetWasm.IMGUI.Input;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.Browser.Host;

public sealed class ImGuiBrowserHost : IDisposable
{
    private readonly ImGuiContext _ctx;
    private readonly Action<ImGuiContext> _renderFrame;
    private readonly InputEvent[] _eventBuffer = new InputEvent[256];
    private readonly Rect[] _textInputRects = new Rect[16];
    private int _lastTextInputRectCount = -1;
    private GlyphMetric[] _glyphOutBuffer = new GlyphMetric[256];
    private JSSubscription? _frameSub;
    private double _lastTimeMs;
    private bool _hasLastTime;

    public ImGuiContext Context => _ctx;

    public ImGuiBrowserHost(Action<ImGuiContext> renderFrame, ImGuiContext? context = null)
    {
        _ctx = context ?? new ImGuiContext();
        _renderFrame = renderFrame ?? throw new ArgumentNullException(nameof(renderFrame));
    }

    public async Task<string> StartAsync(string canvasSelector)
    {
        string initJson = await ImGuiInterop.InitWebGpu(canvasSelector);
        float vw = ImGuiInterop.GetViewportWidth();
        float vh = ImGuiInterop.GetViewportHeight();
        float dpr = ImGuiInterop.GetDpr();
        _ctx.Input.SetInitialViewport(vw, vh, dpr);

        _ctx.Glyphs.Clear();
        _ctx.PrewarmDefaultFonts();
        UploadPendingGlyphs();

        _frameSub?.Dispose();
        _frameSub = ImGuiInterop.SetFrameHandler(StepFrame);
        ImGuiInterop.WakeRenderer();
        return initJson;
    }

    public void RequestRedraw()
    {
        _ctx.RequestRedraw();
        ImGuiInterop.WakeRenderer();
    }

    private bool StepFrame(double timeMs)
    {
        float dt = _hasLastTime ? (float)((timeMs - _lastTimeMs) * 0.001) : (1f / 60f);
        _lastTimeMs = timeMs;
        _hasLastTime = true;
        if (dt <= 0f || dt > 0.25f) dt = 1f / 60f;

        int eventCount = ImGuiInterop.DrainInputEvents(
            MemoryMarshal.AsBytes(_eventBuffer.AsSpan()),
            _eventBuffer.Length);

        _ctx.BeginFrame(_eventBuffer.AsSpan(0, eventCount), dt);
        _ctx.ClearPendingClipboardWrite();

        if (_ctx.Input.DprChangedThisFrame)
        {
            _ctx.Glyphs.Clear();
            _ctx.PrewarmDefaultFonts();
            UploadPendingGlyphs();
            _ctx.RequestRedraw();
        }

        // Forward any clipboard/IME text payloads after BeginFrame clears previous frame's flags
        for (int i = 0; i < eventCount; i++)
        {
            uint t = _eventBuffer[i].Type;
            if (t == (uint)InputEventType.ClipboardPaste || t == (uint)InputEventType.ImeCommit)
            {
                string? payload = ImGuiInterop.DrainTextPayload();
                if (!string.IsNullOrEmpty(payload))
                {
                    _ctx.Input.SetTextPayload(
                        payload.AsSpan(),
                        isPaste: t == (uint)InputEventType.ClipboardPaste,
                        isImeCommit: t == (uint)InputEventType.ImeCommit);
                }
            }
        }

        _renderFrame(_ctx);
        _ctx.EndFrame();

        if (UploadPendingGlyphs())
        {
            _ctx.RequestRedraw();
        }

        if (!string.IsNullOrEmpty(_ctx.PendingClipboardWrite))
        {
            ImGuiInterop.SetClipboardText(_ctx.PendingClipboardWrite);
        }

        int textRegionCount = _ctx.HitTests.CopyCurrentTextInputRects(_textInputRects);
        if (textRegionCount > 0 || _lastTextInputRectCount != 0)
        {
            ImGuiInterop.SyncTextInputRegions(
                MemoryMarshal.AsBytes(_textInputRects.AsSpan(0, textRegionCount)),
                textRegionCount);
            _lastTextInputRectCount = textRegionCount;
        }

        if (_ctx.TextFocusedId != 0)
        {
            var r = _ctx.TextFocusedCaretRect;
            ImGuiInterop.SyncTextInputBridge(1, r.X, r.Y, r.Width, r.Height);
        }
        else
        {
            ImGuiInterop.SyncTextInputBridge(0, 0, 0, 0, 0);
        }

        var prims = MemoryMarshal.AsBytes(_ctx.DrawList.MergedPrimitives);
        var clips = MemoryMarshal.AsBytes(_ctx.DrawList.ClipRects);
        var batches = MemoryMarshal.AsBytes(_ctx.DrawList.MergedBatches);

        ImGuiInterop.FlushFrame(
            prims, _ctx.DrawList.MergedPrimitives.Length,
            clips, _ctx.DrawList.ClipRects.Length,
            batches, _ctx.DrawList.MergedBatches.Length,
            _ctx.Input.ViewportWidth,
            _ctx.Input.ViewportHeight,
            _ctx.Input.Dpr,
            (int)_ctx.Cursor,
            _ctx.Theme.CanvasBg.Packed);

        return _ctx.NeedsRedraw;
    }

    private bool UploadPendingGlyphs()
    {
        if (!_ctx.Glyphs.HasPendingGlyphs) return false;

        bool uploadedAny = false;
        bool atlasReset = false;
        float dpr = _ctx.Input.Dpr;

        for (int i = 0; i < _ctx.Glyphs.MissingBatchCount; i++)
        {
            ref var batch = ref _ctx.Glyphs.GetMissingBatch(i);
            if (batch.Count == 0) continue;

            if (_glyphOutBuffer.Length < batch.Count)
            {
                int newCap = _glyphOutBuffer.Length;
                while (newCap < batch.Count) newCap *= 2;
                _glyphOutBuffer = new GlyphMetric[newCap];
            }

            int res = ImGuiInterop.RequestGlyphs(
                (int)batch.Family,
                batch.FontSize,
                dpr,
                batch.Codepoints.AsSpan(0, batch.Count),
                MemoryMarshal.AsBytes(_glyphOutBuffer.AsSpan(0, batch.Count)));

            if (res < 0)
            {
                atlasReset = true;
                res = -res;
            }

            if (res > 0)
            {
                uploadedAny = true;
                for (int g = 0; g < res; g++)
                {
                    _ctx.Glyphs.Put(batch.Family, batch.SizeTenths, in _glyphOutBuffer[g]);
                }
            }
        }

        _ctx.Glyphs.ClearMissing();

        if (atlasReset)
        {
            _ctx.Glyphs.Clear();
            _ctx.PrewarmDefaultFonts();
        }

        return uploadedAny || atlasReset;
    }

    public void Dispose()
    {
        _frameSub?.Dispose();
        _frameSub = null;
    }
}

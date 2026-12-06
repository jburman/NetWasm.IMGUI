using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;

namespace NetWasm.IMGUI.Browser.Interop;

public static class ImGuiInterop
{
    [JSImport("initWebGpu", "nwimgui.host")]
    public static extern Task<string> InitWebGpu(string canvasSelector);

    [JSImport("setFrameHandler", "nwimgui.host")]
    public static extern JSSubscription SetFrameHandler(Func<double, bool> onFrame);

    [JSImport("wakeRenderer", "nwimgui.host")]
    public static extern void WakeRenderer();

    [JSImport("flushFrame", "nwimgui.host")]
    public static extern void FlushFrame(
        ReadOnlySpan<byte> primitives, int primCount,
        ReadOnlySpan<byte> clipRects, int clipCount,
        ReadOnlySpan<byte> batches, int batchCount,
        float vw, float vh, float dpr, int cursorStyle, uint clearColor);

    [JSImport("drainInputEvents", "nwimgui.host")]
    public static extern int DrainInputEvents(Span<byte> outEvents, int maxEvents);

    [JSImport("getViewportWidth", "nwimgui.host")]
    public static extern float GetViewportWidth();

    [JSImport("getViewportHeight", "nwimgui.host")]
    public static extern float GetViewportHeight();

    [JSImport("getDpr", "nwimgui.host")]
    public static extern float GetDpr();

    [JSImport("requestGlyphs", "nwimgui.host")]
    public static extern int RequestGlyphs(
        int fontFamily, float fontSize, float dpr,
        ReadOnlySpan<uint> codepoints, Span<byte> outMetrics);

    [JSImport("uploadImageTexture", "nwimgui.host")]
    public static extern void UploadImageTexture(
        int textureId, ReadOnlySpan<byte> rgba, int width, int height);

    [JSImport("destroyImageTexture", "nwimgui.host")]
    public static extern void DestroyImageTexture(int textureId);

    [JSImport("syncTextInputBridge", "nwimgui.host")]
    public static extern void SyncTextInputBridge(int active, float x, float y, float w, float h);

    [JSImport("syncTextInputRegions", "nwimgui.host")]
    public static extern void SyncTextInputRegions(ReadOnlySpan<byte> rects, int count);

    [JSImport("drainTextPayload", "nwimgui.host")]
    public static extern string? DrainTextPayload();

    [JSImport("setClipboardText", "nwimgui.host")]
    public static extern void SetClipboardText(string text);

    [JSImport("downloadTextFile", "nwimgui.host")]
    public static extern void DownloadTextFile(string filename, string content);

    [JSImport("openTextFile", "nwimgui.host")]
    public static extern Task<string?> OpenTextFile();
}

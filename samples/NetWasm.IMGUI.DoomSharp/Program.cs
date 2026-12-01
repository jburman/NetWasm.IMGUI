using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using NetWasm.IMGUI.Browser.Host;

namespace NetWasm.IMGUI.DoomSharp;

public static partial class DoomSharpExports
{
    private static ImGuiBrowserHost? _host;
    private static DoomSharpApp? _app;

    [JSExport("start")]
    public static async Task<string> Start(string canvasSelector)
    {
        _host?.Dispose();
        _app?.Dispose();
        _app = new DoomSharpApp();
        _host = new ImGuiBrowserHost(_app.RenderFrame);
        _app.Attach(canvasSelector, () => _host?.RequestRedraw());
        string status = await _host.StartAsync(canvasSelector);
        _ = _app.LoadFreedoomAsync();
        return status;
    }

    [JSExport("stop")]
    public static void Stop()
    {
        _app?.Dispose();
        _host?.Dispose();
        _app = null;
        _host = null;
    }
}

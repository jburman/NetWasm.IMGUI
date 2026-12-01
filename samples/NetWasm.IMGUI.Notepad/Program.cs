using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using NetWasm.IMGUI.Browser.Host;

namespace NetWasm.IMGUI.Notepad;

public static partial class NotepadExports
{
    private static ImGuiBrowserHost? _host;
    private static NotepadApp? _app;

    [JSExport("start")]
    public static async Task<string> Start(string canvasSelector)
    {
        _host?.Dispose();
        _app = new NotepadApp();
        _host = new ImGuiBrowserHost(_app.RenderFrame);
        _app.AttachRedraw(() => _host?.RequestRedraw());
        return await _host.StartAsync(canvasSelector);
    }

    [JSExport("stop")]
    public static void Stop()
    {
        _host?.Dispose();
        _host = null;
        _app = null;
    }
}

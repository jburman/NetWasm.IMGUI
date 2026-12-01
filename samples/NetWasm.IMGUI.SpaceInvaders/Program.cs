using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using NetWasm.IMGUI.Browser.Host;

namespace NetWasm.IMGUI.SpaceInvaders;

public static partial class SpaceInvadersExports
{
    private static ImGuiBrowserHost? _host;
    private static SpaceInvadersApp? _app;

    [JSExport("start")]
    public static async Task<string> Start(string canvasSelector)
    {
        _host?.Dispose();
        _app = new SpaceInvadersApp();
        _host = new ImGuiBrowserHost(_app.RenderFrame);
        string status = await _host.StartAsync(canvasSelector);
        _app.UploadAssets();
        return status;
    }

    [JSExport("stop")]
    public static void Stop()
    {
        _app?.DisposeAssets();
        _host?.Dispose();
        _host = null;
        _app = null;
    }
}

using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using NetWasm.IMGUI.Browser.Host;

namespace NetWasm.IMGUI.LaserHockey;

public static partial class LaserHockeyExports
{
    private static ImGuiBrowserHost? _host;
    private static LaserHockeyApp? _app;

    [JSExport("start")]
    public static Task<string> Start(string canvasSelector)
    {
        _host?.Dispose();
        _app = new LaserHockeyApp();
        _host = new ImGuiBrowserHost(_app.RenderFrame);
        return _host.StartAsync(canvasSelector);
    }

    [JSExport("stop")]
    public static void Stop()
    {
        _host?.Dispose();
        _host = null;
        _app = null;
    }
}

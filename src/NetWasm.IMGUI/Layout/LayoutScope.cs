using NetWasm.IMGUI.Context;

namespace NetWasm.IMGUI.Layout;

/// <summary>Zero-allocation container scope closed automatically via C# using().</summary>
public readonly ref struct LayoutScope
{
    private readonly ImGuiContext _ctx;
    public int NodeIndex { get; }

    internal LayoutScope(ImGuiContext ctx, int nodeIndex)
    {
        _ctx = ctx;
        NodeIndex = nodeIndex;
    }

    public void Dispose()
    {
        _ctx.EndContainer();
    }
}

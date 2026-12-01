using System;

namespace NetWasm.IMGUI.Drawing;

/// <summary>
/// Pooled clip-rect table and active stack. Each pushed rect intersects the current top clip rect
/// and registers an immutable entry in the frame's GpuClipRect[] table with zero heap allocations.
/// </summary>
public sealed class ClipStack
{
    private GpuClipRect[] _rects = new GpuClipRect[64];
    private int _rectCount;

    private ushort[] _stack = new ushort[32];
    private int _stackDepth;

    public int RectCount => _rectCount;
    public ushort CurrentIndex => _stackDepth > 0 ? _stack[_stackDepth - 1] : (ushort)0;
    public GpuClipRect CurrentRect => _rectCount > 0 ? _rects[CurrentIndex] : default;
    public ReadOnlySpan<GpuClipRect> Rects => _rects.AsSpan(0, _rectCount);

    public void Reset(float viewportWidth, float viewportHeight)
    {
        _rectCount = 1;
        _rects[0] = new GpuClipRect(0f, 0f, MathF.Max(0f, viewportWidth), MathF.Max(0f, viewportHeight));
        _stackDepth = 1;
        _stack[0] = 0;
    }

    public ushort Push(Rect clipRect)
    {
        var requested = GpuClipRect.FromRect(clipRect);
        var intersected = _stackDepth > 0
            ? GpuClipRect.Intersect(_rects[CurrentIndex], requested)
            : requested;

        if (_rectCount == _rects.Length)
        {
            Array.Resize(ref _rects, _rects.Length * 2);
        }

        ushort idx = (ushort)_rectCount;
        _rects[_rectCount++] = intersected;

        if (_stackDepth == _stack.Length)
        {
            Array.Resize(ref _stack, _stack.Length * 2);
        }

        _stack[_stackDepth++] = idx;
        return idx;
    }

    public void Pop()
    {
        if (_stackDepth > 1)
        {
            _stackDepth--;
        }
    }
}

using System;
using NetWasm.IMGUI.Drawing;

namespace NetWasm.IMGUI.Context;

public struct HitTestEntry
{
    public uint WidgetId;
    public Rect Bounds;
    public GpuClipRect ClipRect;
    public ZLayer Layer;
    public bool IsInteractive;
    public bool BlocksPointer;
    public bool Focusable;
    public bool IsTextInput;
}

/// <summary>
/// Double-buffered hit-test cache populated at EndFrame() and queried in reverse ZLayer order
/// during the following frame's BeginFrame() and widget recording.
/// </summary>
public sealed class HitTestCache
{
    private HitTestEntry[] _prev = new HitTestEntry[256];
    private int _prevCount;

    private HitTestEntry[] _curr = new HitTestEntry[256];
    private int _currCount;

    private uint[] _prevFocusable = new uint[64];
    private int _prevFocusableCount;

    private uint[] _currFocusable = new uint[64];
    private int _currFocusableCount;

    public ReadOnlySpan<HitTestEntry> PreviousEntries => _prev.AsSpan(0, _prevCount);
    public ReadOnlySpan<uint> PreviousFocusables => _prevFocusable.AsSpan(0, _prevFocusableCount);

    public void BeginFrame()
    {
        // Swap current -> previous
        (_prev, _curr) = (_curr, _prev);
        _prevCount = _currCount;
        _currCount = 0;

        (_prevFocusable, _currFocusable) = (_currFocusable, _prevFocusable);
        _prevFocusableCount = _currFocusableCount;
        _currFocusableCount = 0;
    }

    public void Record(in HitTestEntry entry)
    {
        if (_currCount == _curr.Length)
        {
            Array.Resize(ref _curr, _curr.Length * 2);
        }
        _curr[_currCount++] = entry;

        if (entry.Focusable && entry.WidgetId != 0)
        {
            if (_currFocusableCount == _currFocusable.Length)
            {
                Array.Resize(ref _currFocusable, _currFocusable.Length * 2);
            }
            _currFocusable[_currFocusableCount++] = entry.WidgetId;
        }
    }

    public bool TryGetPreviousRect(uint widgetId, out Rect bounds, out GpuClipRect clipRect)
    {
        for (int i = _prevCount - 1; i >= 0; i--)
        {
            if (_prev[i].WidgetId == widgetId)
            {
                bounds = _prev[i].Bounds;
                clipRect = _prev[i].ClipRect;
                return true;
            }
        }
        bounds = Rect.Empty;
        clipRect = default;
        return false;
    }

    /// <summary>
    /// Returns the topmost interactive WidgetId under pointerPos, respecting clip rects and ZLayer blocking.
    /// </summary>
    public uint HitTest(Vec2 pointerPos)
    {
        for (int layer = (int)ZLayer.Tooltip; layer >= 0; layer--)
        {
            for (int i = _prevCount - 1; i >= 0; i--)
            {
                ref readonly var e = ref _prev[i];
                if ((int)e.Layer != layer) continue;
                if (!e.ClipRect.Contains(pointerPos.X, pointerPos.Y)) continue;
                if (!e.Bounds.Contains(pointerPos)) continue;

                if (e.IsInteractive)
                {
                    return e.WidgetId;
                }
                if (e.BlocksPointer)
                {
                    return 0;
                }
            }
        }
        return 0;
    }

    /// <summary>
    /// Finds the topmost scrollable/wheel-target WidgetId under pointerPos (ignoring non-wheel overlays unless they block pointer).
    /// </summary>
    public bool IsBlockedByHigherLayer(Vec2 pointerPos, ZLayer myLayer)
    {
        for (int layer = (int)ZLayer.Tooltip; layer > (int)myLayer; layer--)
        {
            for (int i = _prevCount - 1; i >= 0; i--)
            {
                ref readonly var e = ref _prev[i];
                if ((int)e.Layer != layer) continue;
                if (!e.ClipRect.Contains(pointerPos.X, pointerPos.Y)) continue;
                if (e.Bounds.Contains(pointerPos) && (e.BlocksPointer || e.IsInteractive))
                {
                    return true;
                }
            }
        }
        return false;
    }

    public bool HasAnyInLayer(ZLayer layer)
    {
        for (int i = 0; i < _prevCount; i++)
        {
            if (_prev[i].Layer == layer) return true;
        }
        return false;
    }

    public uint GetNextFocusable(uint currentFocusedId, bool reverse)
    {
        if (_prevFocusableCount == 0) return 0;

        int found = -1;
        for (int i = 0; i < _prevFocusableCount; i++)
        {
            if (_prevFocusable[i] == currentFocusedId)
            {
                found = i;
                break;
            }
        }

        if (found < 0)
        {
            return reverse ? _prevFocusable[_prevFocusableCount - 1] : _prevFocusable[0];
        }

        int next = reverse
            ? (found - 1 + _prevFocusableCount) % _prevFocusableCount
            : (found + 1) % _prevFocusableCount;
        return _prevFocusable[next];
    }

    public int CopyCurrentTextInputRects(Span<Rect> destination)
    {
        if (destination.IsEmpty || _currCount == 0) return 0;

        bool hasPopupBlocker = false;
        for (int i = 0; i < _currCount; i++)
        {
            ref readonly var e = ref _curr[i];
            if (e.Layer >= ZLayer.Popup && e.BlocksPointer)
            {
                hasPopupBlocker = true;
                break;
            }
        }

        int written = 0;
        for (int i = 0; i < _currCount && written < destination.Length; i++)
        {
            ref readonly var e = ref _curr[i];
            if (!e.IsTextInput) continue;
            if (hasPopupBlocker && e.Layer < ZLayer.Popup) continue;

            var visible = Rect.Intersect(e.Bounds, e.ClipRect.ToRect());
            if (visible.Width > 0f && visible.Height > 0f)
            {
                destination[written++] = visible;
            }
        }
        return written;
    }

    public void Clear()
    {
        _prevCount = 0;
        _currCount = 0;
        _prevFocusableCount = 0;
        _currFocusableCount = 0;
    }
}

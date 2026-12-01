using System;

namespace NetWasm.IMGUI.Context;

public struct WidgetState
{
    public uint Id;
    public int LastSeenFrame;
    public float ScrollX;
    public float ScrollY;
    public float FloatValue;
    public float HoverT;
    public float ActiveT;
    public int CaretIndex;
    public int SelectionAnchor;
    public bool BoolFlag;
    public bool Occupied;
}

/// <summary>
/// Open-addressed flat struct table mapping WidgetId -> WidgetState.
/// Supports O(1) lookup, zero per-frame allocations, and pruning entries unseen for &gt;120 frames.
/// </summary>
public sealed class WidgetStateStore
{
    private WidgetState[] _entries = new WidgetState[256];
    private int _count;

    public int Count => _count;

    public ref WidgetState GetOrCreate(uint id, int currentFrame)
    {
        if (id == 0) id = 1;

        // Grow when load factor exceeds 65%
        if ((_count + 1) * 10 >= _entries.Length * 6)
        {
            Rehash(_entries.Length * 2);
        }

        int mask = _entries.Length - 1;
        int idx = (int)(id & (uint)mask);
        while (true)
        {
            ref var entry = ref _entries[idx];
            if (!entry.Occupied)
            {
                entry = default;
                entry.Id = id;
                entry.LastSeenFrame = currentFrame;
                entry.Occupied = true;
                _count++;
                return ref entry;
            }

            if (entry.Id == id)
            {
                entry.LastSeenFrame = currentFrame;
                return ref entry;
            }

            idx = (idx + 1) & mask;
        }
    }

    public bool TryGet(uint id, out WidgetState state)
    {
        if (id == 0)
        {
            state = default;
            return false;
        }

        int mask = _entries.Length - 1;
        int idx = (int)(id & (uint)mask);
        while (true)
        {
            ref readonly var entry = ref _entries[idx];
            if (!entry.Occupied)
            {
                state = default;
                return false;
            }
            if (entry.Id == id)
            {
                state = entry;
                return true;
            }
            idx = (idx + 1) & mask;
        }
    }

    public void PruneStale(int currentFrame, int maxUnseenFrames = 120)
    {
        bool removedAny = false;
        for (int i = 0; i < _entries.Length; i++)
        {
            if (_entries[i].Occupied && (currentFrame - _entries[i].LastSeenFrame) > maxUnseenFrames)
            {
                _entries[i] = default;
                _count--;
                removedAny = true;
            }
        }

        if (removedAny)
        {
            Rehash(_entries.Length);
        }
    }

    public void Clear()
    {
        Array.Clear(_entries, 0, _entries.Length);
        _count = 0;
    }

    private void Rehash(int newCapacity)
    {
        var old = _entries;
        _entries = new WidgetState[newCapacity];
        _count = 0;
        int mask = newCapacity - 1;

        for (int i = 0; i < old.Length; i++)
        {
            if (!old[i].Occupied) continue;
            int idx = (int)(old[i].Id & (uint)mask);
            while (_entries[idx].Occupied)
            {
                idx = (idx + 1) & mask;
            }
            _entries[idx] = old[i];
            _count++;
        }
    }
}

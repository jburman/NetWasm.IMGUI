using System;

namespace NetWasm.IMGUI.Context;

/// <summary>Hierarchical FNV-1a 32-bit ID stack with zero per-frame allocations.</summary>
public sealed class IdStack
{
    private const uint FnvOffsetBasis = 2166136261u;
    private const uint FnvPrime = 16777619u;

    private uint[] _stack = new uint[32];
    private int _depth;

    public uint CurrentSeed => _depth > 0 ? _stack[_depth - 1] : FnvOffsetBasis;

    public void Reset()
    {
        _depth = 1;
        _stack[0] = FnvOffsetBasis;
    }

    public void PushId(ReadOnlySpan<char> key)
    {
        uint id = GetId(key);
        PushRaw(id);
    }

    public void PushId(int intKey)
    {
        uint id = GetId(intKey);
        PushRaw(id);
    }

    public void PushId(uint uintKey)
    {
        uint id = GetId(uintKey);
        PushRaw(id);
    }

    public void PopId()
    {
        if (_depth > 1)
        {
            _depth--;
        }
    }

    public uint GetId(ReadOnlySpan<char> key)
    {
        uint hash = CurrentSeed;
        for (int i = 0; i < key.Length; i++)
        {
            char c = key[i];
            hash ^= (byte)(c & 0xFF);
            hash *= FnvPrime;
            hash ^= (byte)(c >> 8);
            hash *= FnvPrime;
        }
        return hash == 0 ? 1u : hash;
    }

    public uint GetId(int key) => GetId(unchecked((uint)key));

    public uint GetId(uint key)
    {
        uint hash = CurrentSeed;
        hash ^= key & 0xFFu;
        hash *= FnvPrime;
        hash ^= (key >> 8) & 0xFFu;
        hash *= FnvPrime;
        hash ^= (key >> 16) & 0xFFu;
        hash *= FnvPrime;
        hash ^= (key >> 24) & 0xFFu;
        hash *= FnvPrime;
        return hash == 0 ? 1u : hash;
    }

    private void PushRaw(uint id)
    {
        if (_depth == _stack.Length)
        {
            Array.Resize(ref _stack, _stack.Length * 2);
        }
        _stack[_depth++] = id;
    }
}

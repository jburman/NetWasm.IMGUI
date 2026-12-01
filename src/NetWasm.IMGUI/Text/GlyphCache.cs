using System;

namespace NetWasm.IMGUI.Text;

/// <summary>
/// Zero-allocation open-addressed glyph metric cache keyed by (FontFamily, SizeTenths, Codepoint).
/// Collects missing codepoints per (FontFamily, SizeTenths) batch for end-of-frame JS atlas upload.
/// </summary>
public sealed class GlyphCache
{
    private struct Entry
    {
        public ulong Key;
        public GlyphMetric Metric;
        public bool Occupied;
    }

    public struct MissingBatch
    {
        public FontFamily Family;
        public float FontSize;
        public int SizeTenths;
        public uint[] Codepoints;
        public int Count;
    }

    private Entry[] _entries = new Entry[1024];
    private int _count;

    private MissingBatch[] _missingBatches = new MissingBatch[8];
    private int _missingBatchCount;

    public int Count => _count;
    public bool HasPendingGlyphs
    {
        get
        {
            for (int i = 0; i < _missingBatchCount; i++)
            {
                if (_missingBatches[i].Count > 0) return true;
            }
            return false;
        }
    }

    public int MissingBatchCount => _missingBatchCount;
    public ref MissingBatch GetMissingBatch(int index) => ref _missingBatches[index];

    public static int QuantizeSizeTenths(float fontSize) =>
        Math.Clamp((int)MathF.Round(fontSize * 10f), 40, 2000);

    public static ulong MakeKey(FontFamily family, int sizeTenths, uint codepoint) =>
        (codepoint & 0xFFFFFFul)
        | (((ulong)(uint)sizeTenths & 0xFFFFul) << 24)
        | (((ulong)(uint)family & 0xFFul) << 40);

    private static int HashKey(ulong key)
    {
        key ^= key >> 33;
        key *= 0xff51afd7ed558ccdUL;
        key ^= key >> 33;
        key *= 0xc4ceb9fe1a85ec53UL;
        key ^= key >> 33;
        return (int)(key & 0x7FFFFFFFul);
    }

    public bool TryGet(FontFamily family, float fontSize, uint codepoint, out GlyphMetric metric)
    {
        int sizeTenths = QuantizeSizeTenths(fontSize);
        ulong key = MakeKey(family, sizeTenths, codepoint);
        int mask = _entries.Length - 1;
        int idx = HashKey(key) & mask;

        while (true)
        {
            ref readonly var e = ref _entries[idx];
            if (!e.Occupied)
            {
                metric = default;
                return false;
            }
            if (e.Key == key)
            {
                metric = e.Metric;
                return true;
            }
            idx = (idx + 1) & mask;
        }
    }

    public void Put(FontFamily family, float fontSize, in GlyphMetric metric)
    {
        int sizeTenths = QuantizeSizeTenths(fontSize);
        ulong key = MakeKey(family, sizeTenths, metric.Codepoint);
        PutKey(key, in metric);
    }

    public void Put(FontFamily family, int sizeTenths, in GlyphMetric metric)
    {
        ulong key = MakeKey(family, sizeTenths, metric.Codepoint);
        PutKey(key, in metric);
    }

    private void PutKey(ulong key, in GlyphMetric metric)
    {
        if ((_count + 1) * 10 >= _entries.Length * 6)
        {
            Rehash(_entries.Length * 2);
        }

        int mask = _entries.Length - 1;
        int idx = HashKey(key) & mask;
        while (true)
        {
            ref var e = ref _entries[idx];
            if (!e.Occupied)
            {
                e.Key = key;
                e.Metric = metric;
                e.Occupied = true;
                _count++;
                return;
            }
            if (e.Key == key)
            {
                e.Metric = metric;
                return;
            }
            idx = (idx + 1) & mask;
        }
    }

    public void EnqueueMissing(FontFamily family, float fontSize, uint codepoint)
    {
        if (codepoint < 32 || codepoint == 127) return;
        int sizeTenths = QuantizeSizeTenths(fontSize);

        int batchIdx = -1;
        for (int i = 0; i < _missingBatchCount; i++)
        {
            if (_missingBatches[i].Family == family && _missingBatches[i].SizeTenths == sizeTenths)
            {
                batchIdx = i;
                break;
            }
        }

        if (batchIdx < 0)
        {
            if (_missingBatchCount == _missingBatches.Length)
            {
                Array.Resize(ref _missingBatches, _missingBatches.Length * 2);
            }
            batchIdx = _missingBatchCount++;
            _missingBatches[batchIdx] = new MissingBatch
            {
                Family = family,
                FontSize = sizeTenths * 0.1f,
                SizeTenths = sizeTenths,
                Codepoints = _missingBatches[batchIdx].Codepoints ?? new uint[128],
                Count = 0,
            };
        }

        ref var batch = ref _missingBatches[batchIdx];
        for (int i = 0; i < batch.Count; i++)
        {
            if (batch.Codepoints[i] == codepoint) return;
        }

        if (batch.Count == batch.Codepoints.Length)
        {
            Array.Resize(ref batch.Codepoints, batch.Codepoints.Length * 2);
        }
        batch.Codepoints[batch.Count++] = codepoint;
    }

    public void PrewarmAscii(FontFamily family, float fontSize)
    {
        for (uint cp = 32; cp <= 126; cp++)
        {
            if (!TryGet(family, fontSize, cp, out _))
            {
                EnqueueMissing(family, fontSize, cp);
            }
        }
    }

    public void ClearMissing()
    {
        for (int i = 0; i < _missingBatchCount; i++)
        {
            _missingBatches[i].Count = 0;
        }
    }

    public void Clear()
    {
        Array.Clear(_entries, 0, _entries.Length);
        _count = 0;
        ClearMissing();
    }

    private void Rehash(int newCap)
    {
        var old = _entries;
        _entries = new Entry[newCap];
        _count = 0;
        int mask = newCap - 1;
        for (int i = 0; i < old.Length; i++)
        {
            if (!old[i].Occupied) continue;
            int idx = HashKey(old[i].Key) & mask;
            while (_entries[idx].Occupied)
            {
                idx = (idx + 1) & mask;
            }
            _entries[idx] = old[i];
            _count++;
        }
    }
}

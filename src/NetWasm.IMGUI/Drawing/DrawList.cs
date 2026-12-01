using System;

namespace NetWasm.IMGUI.Drawing;

/// <summary>
/// Pooled, zero-allocation immediate-mode GPU primitive collector partitioned by ZLayer.
/// Merges layers back-to-front and coalesces consecutive primitives sharing a TextureId into DrawBatches.
/// </summary>
public sealed class DrawList
{
    public const int LayerCount = 5;

    private struct LayerBuffer
    {
        public DrawPrimitive[] Primitives;
        public uint[] TextureIds;
        public int Count;
    }

    private readonly LayerBuffer[] _layers = new LayerBuffer[LayerCount];
    private DrawPrimitive[] _mergedPrimitives = new DrawPrimitive[1024];
    private int _mergedPrimitiveCount;

    private DrawBatch[] _mergedBatches = new DrawBatch[32];
    private int _mergedBatchCount;

    private ZLayer _currentLayer = ZLayer.Content;

    public ClipStack Clips { get; } = new();

    public ZLayer CurrentLayer
    {
        get => _currentLayer;
        set => _currentLayer = value;
    }

    public ReadOnlySpan<DrawPrimitive> MergedPrimitives => _mergedPrimitives.AsSpan(0, _mergedPrimitiveCount);
    public ReadOnlySpan<DrawBatch> MergedBatches => _mergedBatches.AsSpan(0, _mergedBatchCount);
    public ReadOnlySpan<GpuClipRect> ClipRects => Clips.Rects;

    public int TotalPrimitiveCount
    {
        get
        {
            int sum = 0;
            for (int i = 0; i < LayerCount; i++)
            {
                sum += _layers[i].Count;
            }
            return sum;
        }
    }

    public DrawList()
    {
        for (int i = 0; i < LayerCount; i++)
        {
            _layers[i].Primitives = new DrawPrimitive[i == (int)ZLayer.Content ? 512 : 64];
            _layers[i].TextureIds = new uint[_layers[i].Primitives.Length];
        }
    }

    public void Reset(float viewportWidth, float viewportHeight)
    {
        for (int i = 0; i < LayerCount; i++)
        {
            _layers[i].Count = 0;
        }
        _mergedPrimitiveCount = 0;
        _mergedBatchCount = 0;
        _currentLayer = ZLayer.Content;
        Clips.Reset(viewportWidth, viewportHeight);
    }

    public ushort PushClipRect(Rect rect) => Clips.Push(rect);

    public void PopClipRect() => Clips.Pop();

    public void AddRoundedRect(
        Rect rect,
        Color32 fillColor,
        CornerRadii radii = default,
        Color32 borderColor = default,
        float borderWidth = 0f,
        ushort? clipIndex = null,
        ZLayer? layer = null)
    {
        if (rect.Width <= 0f || rect.Height <= 0f) return;
        if (fillColor.IsTransparent && (borderWidth <= 0f || borderColor.IsTransparent)) return;

        var p = new DrawPrimitive
        {
            X = rect.X,
            Y = rect.Y,
            W = rect.Width,
            H = rect.Height,
            FillColor = fillColor.Packed,
            BorderColor = borderColor.Packed,
            CornerRadii = radii.Pack(),
            FlagsAndClip = DrawPrimitive.PackFlagsAndClip(clipIndex ?? Clips.CurrentIndex, PrimitiveType.RoundedRect),
            BorderWidth = borderWidth,
        };
        AddRaw(in p, 0u, layer ?? _currentLayer);
    }

    public void AddDropShadow(
        Rect rect,
        Color32 shadowColor,
        float blurRadius,
        CornerRadii radii = default,
        Vec2 offset = default,
        ushort? clipIndex = null,
        ZLayer? layer = null)
    {
        if (rect.Width <= 0f || rect.Height <= 0f || shadowColor.IsTransparent || blurRadius <= 0f) return;

        var p = new DrawPrimitive
        {
            X = rect.X + offset.X,
            Y = rect.Y + offset.Y,
            W = rect.Width,
            H = rect.Height,
            FillColor = shadowColor.Packed,
            CornerRadii = radii.Pack(),
            FlagsAndClip = DrawPrimitive.PackFlagsAndClip(clipIndex ?? Clips.CurrentIndex, PrimitiveType.DropShadow),
            BlurRadius = blurRadius,
        };
        AddRaw(in p, 0u, layer ?? _currentLayer);
    }

    public void AddLine(
        Vec2 start,
        Vec2 end,
        Color32 color,
        float thickness = 1f,
        ushort? clipIndex = null,
        ZLayer? layer = null)
    {
        if (color.IsTransparent || thickness <= 0f) return;

        var p = new DrawPrimitive
        {
            X = start.X,
            Y = start.Y,
            W = end.X,
            H = end.Y,
            FillColor = color.Packed,
            FlagsAndClip = DrawPrimitive.PackFlagsAndClip(clipIndex ?? Clips.CurrentIndex, PrimitiveType.Line),
            Param0 = thickness,
        };
        AddRaw(in p, 0u, layer ?? _currentLayer);
    }

    public void AddCircle(
        Vec2 center,
        float radius,
        Color32 fillColor,
        Color32 borderColor = default,
        float borderWidth = 0f,
        float innerRadius = 0f,
        ushort? clipIndex = null,
        ZLayer? layer = null)
    {
        if (radius <= 0f) return;
        if (fillColor.IsTransparent && (borderWidth <= 0f || borderColor.IsTransparent)) return;

        float d = radius * 2f;
        var p = new DrawPrimitive
        {
            X = center.X - radius,
            Y = center.Y - radius,
            W = d,
            H = d,
            FillColor = fillColor.Packed,
            BorderColor = borderColor.Packed,
            FlagsAndClip = DrawPrimitive.PackFlagsAndClip(clipIndex ?? Clips.CurrentIndex, PrimitiveType.Circle),
            BorderWidth = borderWidth,
            Param0 = innerRadius,
        };
        AddRaw(in p, 0u, layer ?? _currentLayer);
    }

    public void AddGlyph(
        Rect rect,
        float u0,
        float v0,
        float u1,
        float v1,
        Color32 color,
        ushort? clipIndex = null,
        ZLayer? layer = null)
    {
        if (rect.Width <= 0f || rect.Height <= 0f || color.IsTransparent) return;

        var p = new DrawPrimitive
        {
            X = rect.X,
            Y = rect.Y,
            W = rect.Width,
            H = rect.Height,
            U0 = u0,
            V0 = v0,
            U1 = u1,
            V1 = v1,
            FillColor = color.Packed,
            FlagsAndClip = DrawPrimitive.PackFlagsAndClip(clipIndex ?? Clips.CurrentIndex, PrimitiveType.Glyph),
        };
        AddRaw(in p, 0u, layer ?? _currentLayer);
    }

    public void AddImage(
        Rect rect,
        uint textureId,
        Color32 tint,
        float u0 = 0f,
        float v0 = 0f,
        float u1 = 1f,
        float v1 = 1f,
        CornerRadii radii = default,
        ushort? clipIndex = null,
        ZLayer? layer = null)
    {
        if (rect.Width <= 0f || rect.Height <= 0f || tint.IsTransparent || textureId == 0) return;

        var p = new DrawPrimitive
        {
            X = rect.X,
            Y = rect.Y,
            W = rect.Width,
            H = rect.Height,
            U0 = u0,
            V0 = v0,
            U1 = u1,
            V1 = v1,
            FillColor = tint.Packed,
            CornerRadii = radii.Pack(),
            FlagsAndClip = DrawPrimitive.PackFlagsAndClip(clipIndex ?? Clips.CurrentIndex, PrimitiveType.Image),
        };
        AddRaw(in p, textureId, layer ?? _currentLayer);
    }

    public void AddRaw(in DrawPrimitive primitive, uint textureId, ZLayer layer)
    {
        ref var buf = ref _layers[(int)layer];
        if (buf.Count == buf.Primitives.Length)
        {
            int newCap = buf.Primitives.Length * 2;
            Array.Resize(ref buf.Primitives, newCap);
            Array.Resize(ref buf.TextureIds, newCap);
        }

        buf.Primitives[buf.Count] = primitive;
        buf.TextureIds[buf.Count] = textureId;
        buf.Count++;
    }

    /// <summary>
    /// Merges all Z-layers back-to-front into MergedPrimitives and coalesces consecutive
    /// primitives with identical TextureId into MergedBatches.
    /// </summary>
    public void BuildMergedBuffers()
    {
        int total = TotalPrimitiveCount;
        _mergedPrimitiveCount = 0;
        _mergedBatchCount = 0;

        if (total == 0)
        {
            return;
        }

        if (_mergedPrimitives.Length < total)
        {
            int newCap = _mergedPrimitives.Length;
            while (newCap < total) newCap *= 2;
            _mergedPrimitives = new DrawPrimitive[newCap];
        }

        bool hasOpenBatch = false;
        uint currentTexId = 0;
        uint batchStart = 0;
        uint batchCount = 0;

        for (int layerIdx = 0; layerIdx < LayerCount; layerIdx++)
        {
            ref var layer = ref _layers[layerIdx];
            int count = layer.Count;
            if (count == 0) continue;

            for (int i = 0; i < count; i++)
            {
                uint texId = layer.TextureIds[i];
                uint outIdx = (uint)_mergedPrimitiveCount;
                _mergedPrimitives[_mergedPrimitiveCount++] = layer.Primitives[i];

                if (!hasOpenBatch)
                {
                    hasOpenBatch = true;
                    currentTexId = texId;
                    batchStart = outIdx;
                    batchCount = 1;
                }
                else if (texId == currentTexId)
                {
                    batchCount++;
                }
                else
                {
                    AppendBatch(batchStart, batchCount, currentTexId);
                    currentTexId = texId;
                    batchStart = outIdx;
                    batchCount = 1;
                }
            }
        }

        if (hasOpenBatch && batchCount > 0)
        {
            AppendBatch(batchStart, batchCount, currentTexId);
        }
    }

    private void AppendBatch(uint startInstance, uint instanceCount, uint textureId)
    {
        if (_mergedBatchCount == _mergedBatches.Length)
        {
            Array.Resize(ref _mergedBatches, _mergedBatches.Length * 2);
        }

        _mergedBatches[_mergedBatchCount++] = new DrawBatch
        {
            StartInstance = startInstance,
            InstanceCount = instanceCount,
            TextureId = textureId,
            Reserved = 0,
        };
    }
}

using System;
using NetWasm.IMGUI.Context;
using NetWasm.IMGUI.Drawing;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.Layout;

/// <summary>
/// Three-pass Clay-style flex layout engine with zero per-frame managed allocations after warm-up.
/// </summary>
public sealed class LayoutEngine
{
    private LayoutNode[] _nodes = new LayoutNode[512];
    private int _nodeCount;

    private char[] _textChars = new char[4096];
    private int _textCharCount;

    private WrappedLine[] _wrappedLines = new WrappedLine[512];
    private int _wrappedLineCount;

    private PaintCmd[] _paintCmds = new PaintCmd[512];
    private int _paintCmdCount;

    private int[] _containerStack = new int[64];
    private int _stackDepth;

    private float _viewportW;
    private float _viewportH;

    public int NodeCount => _nodeCount;
    public int CurrentContainerIndex => _stackDepth > 0 ? _containerStack[_stackDepth - 1] : 0;

    public ref LayoutNode GetNode(int index) => ref _nodes[index];

    public void BeginFrame(float viewportWidth, float viewportHeight)
    {
        _nodeCount = 0;
        _textCharCount = 0;
        _wrappedLineCount = 0;
        _paintCmdCount = 0;
        _stackDepth = 0;
        _viewportW = MathF.Max(1f, viewportWidth);
        _viewportH = MathF.Max(1f, viewportHeight);

        // Root node (index 0)
        int root = AllocNode(new BoxStyle
        {
            Direction = LayoutDirection.Column,
            Width = SizeSpec.Fixed(_viewportW),
            Height = SizeSpec.Fixed(_viewportH),
            ZLayer = ZLayer.Content,
            ImageU1 = 1f,
            ImageV1 = 1f,
        }, widgetId: 0, isInteractive: false, blocksPointer: false, focusable: false);

        _containerStack[_stackDepth++] = root;
    }

    public int BeginContainer(
        in BoxStyle style,
        uint widgetId = 0,
        bool isInteractive = false,
        bool blocksPointer = false,
        bool focusable = false)
    {
        int idx = AllocNode(in style, widgetId, isInteractive, blocksPointer, focusable);
        LinkToCurrentParent(idx);
        if (_stackDepth == _containerStack.Length)
        {
            Array.Resize(ref _containerStack, _containerStack.Length * 2);
        }
        _containerStack[_stackDepth++] = idx;
        return idx;
    }

    public int EndContainer()
    {
        if (_stackDepth > 1)
        {
            return _containerStack[--_stackDepth];
        }
        return 0;
    }

    public int AddLeaf(
        in BoxStyle style,
        uint widgetId = 0,
        bool isInteractive = false,
        bool blocksPointer = false,
        bool focusable = false)
    {
        int idx = AllocNode(in style, widgetId, isInteractive, blocksPointer, focusable);
        LinkToCurrentParent(idx);
        return idx;
    }

    public int AddTextLeaf(
        in BoxStyle style,
        ReadOnlySpan<char> text,
        FontFamily fontFamily,
        float fontSize,
        Color32 textColor,
        TextAlign textAlign = TextAlign.Left,
        bool wordWrap = false,
        bool ellipsis = false,
        bool verticalCenter = false,
        uint widgetId = 0,
        bool isInteractive = false,
        bool blocksPointer = false,
        bool focusable = false)
    {
        int idx = AllocNode(in style, widgetId, isInteractive, blocksPointer, focusable);
        int textStart = AppendText(text);
        ref var n = ref _nodes[idx];
        n.TextStart = textStart;
        n.TextLength = text.Length;
        n.FontFamily = fontFamily;
        n.FontSize = fontSize;
        n.TextColor = textColor;
        n.TextAlign = textAlign;
        n.WordWrap = wordWrap;
        n.Ellipsis = ellipsis;
        n.VerticalCenterText = verticalCenter;
        LinkToCurrentParent(idx);
        return idx;
    }

    public void AddPaintCmd(int nodeIndex, in PaintCmd cmd, ReadOnlySpan<char> text = default)
    {
        if (_paintCmdCount == _paintCmds.Length)
        {
            Array.Resize(ref _paintCmds, _paintCmds.Length * 2);
        }

        int cmdIdx = _paintCmdCount++;
        _paintCmds[cmdIdx] = cmd;
        _paintCmds[cmdIdx].NextCmd = -1;
        if (!text.IsEmpty)
        {
            _paintCmds[cmdIdx].TextStart = AppendText(text);
            _paintCmds[cmdIdx].TextLength = text.Length;
        }

        ref var node = ref _nodes[nodeIndex];
        if (node.FirstPaintCmd < 0)
        {
            node.FirstPaintCmd = cmdIdx;
            node.LastPaintCmd = cmdIdx;
        }
        else
        {
            _paintCmds[node.LastPaintCmd].NextCmd = cmdIdx;
            node.LastPaintCmd = cmdIdx;
        }
    }

    public void SolveAndEmit(
        DrawList drawList,
        HitTestCache hitTests,
        WidgetStateStore states,
        GlyphCache glyphs,
        ITextShaper shaper,
        TextLayout textLayout,
        float dpr)
    {
        // Close any unclosed user scopes defensively
        _stackDepth = 1;
        if (_nodeCount == 0) return;

        // Pass 1: Bottom-Up X sizing
        Pass1BottomUpX(glyphs, shaper);

        // Pass 2: Top-Down X distribution + text wrapping
        Pass2TopDownXAndWrap(glyphs, shaper, textLayout);

        // Pass 3a: Bottom-Up Y sizing (with exact wrapped text heights)
        Pass3aBottomUpY(shaper);

        // Pass 3b: Top-Down Y distribution, scroll clamping, & final coordinates
        Pass3bTopDownYAndPosition(states);

        // Emit phase: back-to-front per ZLayer
        for (int layerIdx = 0; layerIdx < DrawList.LayerCount; layerIdx++)
        {
            var layer = (ZLayer)layerIdx;
            EmitSubtree(0, layer, isRootOfLayer: layer == ZLayer.Content, drawList, hitTests, glyphs, shaper, dpr);
        }
    }

    private void Pass1BottomUpX(GlyphCache glyphs, ITextShaper shaper)
    {
        for (int i = _nodeCount - 1; i >= 0; i--)
        {
            ref var n = ref _nodes[i];
            float padX = n.Style.Padding.Horizontal;
            float contentW = 0f;

            if (n.FirstChild >= 0)
            {
                int flowCount = 0;
                float sumW = 0f;
                float maxW = 0f;
                for (int c = n.FirstChild; c >= 0; c = _nodes[c].NextSibling)
                {
                    ref readonly var child = ref _nodes[c];
                    if (child.Style.Position == PositionMode.Absolute) continue;
                    flowCount++;
                    sumW += child.MeasuredW;
                    if (child.MeasuredW > maxW) maxW = child.MeasuredW;
                }
                if (n.Style.Direction == LayoutDirection.Row && flowCount > 1)
                {
                    sumW += n.Style.Gap * (flowCount - 1);
                }
                contentW = n.Style.Direction == LayoutDirection.Row ? sumW : maxW;
            }
            else if (n.TextLength > 0)
            {
                if (n.WordWrap && n.Style.Width.Kind == SizeKind.Grow)
                {
                    contentW = 0f;
                }
                else
                {
                    contentW = MeasureMaxLineWidth(_textChars.AsSpan(n.TextStart, n.TextLength), glyphs, shaper, n.FontFamily, n.FontSize);
                }
            }

            n.ContentW = contentW + padX;

            if (n.Style.Width.Kind == SizeKind.Fixed)
            {
                n.MeasuredW = MathF.Max(0f, n.Style.Width.Value);
            }
            else if (n.Style.IsScrollArea && n.Style.Width.Kind != SizeKind.Fit)
            {
                n.MeasuredW = ClampSize(0f, n.Style.Width);
            }
            else
            {
                n.MeasuredW = ClampSize(n.ContentW, n.Style.Width);
            }
        }
    }

    private void Pass2TopDownXAndWrap(GlyphCache glyphs, ITextShaper shaper, TextLayout textLayout)
    {
        _nodes[0].FinalW = _viewportW;

        for (int i = 0; i < _nodeCount; i++)
        {
            ref var n = ref _nodes[i];

            if (n.TextLength > 0 && n.FirstChild < 0)
            {
                float availW = MathF.Max(1f, n.FinalW - n.Style.Padding.Horizontal);
                var textSpan = _textChars.AsSpan(n.TextStart, n.TextLength);
                int startIdx = _wrappedLineCount;
                int count = textLayout.Wrap(textSpan, glyphs, shaper, n.FontFamily, n.FontSize, availW, n.WordWrap, ref _wrappedLines, startIdx);
                n.WrappedLineStart = startIdx;
                n.WrappedLineCount = count;
                _wrappedLineCount = startIdx + count;
            }

            if (n.FirstChild < 0) continue;

            float innerW = MathF.Max(0f, n.FinalW - n.Style.Padding.Horizontal);

            if (n.Style.Direction == LayoutDirection.Column)
            {
                for (int c = n.FirstChild; c >= 0; c = _nodes[c].NextSibling)
                {
                    ref var child = ref _nodes[c];
                    float refW = child.Style.Position == PositionMode.Absolute ? n.FinalW : innerW;
                    child.FinalW = child.Style.Width.Kind switch
                    {
                        SizeKind.Fixed => MathF.Max(0f, child.Style.Width.Value),
                        SizeKind.Percent => ClampSize(refW * child.Style.Width.Value, child.Style.Width),
                        SizeKind.Grow => ClampSize(refW, child.Style.Width),
                        _ => ClampSize(MathF.Min(child.MeasuredW, refW), child.Style.Width),
                    };
                }
            }
            else // Row
            {
                int flowCount = 0;
                float usedW = 0f;
                float totalWeight = 0f;

                for (int c = n.FirstChild; c >= 0; c = _nodes[c].NextSibling)
                {
                    ref var child = ref _nodes[c];
                    if (child.Style.Position == PositionMode.Absolute)
                    {
                        child.FinalW = child.Style.Width.Kind switch
                        {
                            SizeKind.Fixed => MathF.Max(0f, child.Style.Width.Value),
                            SizeKind.Percent => ClampSize(n.FinalW * child.Style.Width.Value, child.Style.Width),
                            _ => ClampSize(child.MeasuredW, child.Style.Width),
                        };
                        continue;
                    }

                    flowCount++;
                    if (child.Style.Width.Kind == SizeKind.Grow)
                    {
                        totalWeight += child.Style.Width.Weight > 0f ? child.Style.Width.Weight : 1f;
                    }
                    else
                    {
                        float w = child.Style.Width.Kind switch
                        {
                            SizeKind.Fixed => MathF.Max(0f, child.Style.Width.Value),
                            SizeKind.Percent => ClampSize(innerW * child.Style.Width.Value, child.Style.Width),
                            _ => ClampSize(child.MeasuredW, child.Style.Width),
                        };
                        child.FinalW = w;
                        usedW += w;
                    }
                }

                if (flowCount > 1)
                {
                    usedW += n.Style.Gap * (flowCount - 1);
                }

                float remainingW = MathF.Max(0f, innerW - usedW);
                if (totalWeight > 0f)
                {
                    for (int c = n.FirstChild; c >= 0; c = _nodes[c].NextSibling)
                    {
                        ref var child = ref _nodes[c];
                        if (child.Style.Position == PositionMode.Absolute) continue;
                        if (child.Style.Width.Kind == SizeKind.Grow)
                        {
                            float wt = child.Style.Width.Weight > 0f ? child.Style.Width.Weight : 1f;
                            child.FinalW = ClampSize(remainingW * (wt / totalWeight), child.Style.Width);
                        }
                    }
                }
            }
        }
    }

    private void Pass3aBottomUpY(ITextShaper shaper)
    {
        for (int i = _nodeCount - 1; i >= 0; i--)
        {
            ref var n = ref _nodes[i];
            float padY = n.Style.Padding.Vertical;
            float contentH = 0f;

            if (n.FirstChild >= 0)
            {
                int flowCount = 0;
                float sumH = 0f;
                float maxH = 0f;
                for (int c = n.FirstChild; c >= 0; c = _nodes[c].NextSibling)
                {
                    ref readonly var child = ref _nodes[c];
                    if (child.Style.Position == PositionMode.Absolute) continue;
                    flowCount++;
                    sumH += child.MeasuredH;
                    if (child.MeasuredH > maxH) maxH = child.MeasuredH;
                }
                if (n.Style.Direction == LayoutDirection.Column && flowCount > 1)
                {
                    sumH += n.Style.Gap * (flowCount - 1);
                }
                contentH = n.Style.Direction == LayoutDirection.Column ? sumH : maxH;
            }
            else if (n.TextLength > 0)
            {
                float lineH = shaper.GetLineHeight(n.FontFamily, n.FontSize);
                contentH = Math.Max(1, n.WrappedLineCount) * lineH;
            }

            n.ContentH = contentH + padY;

            if (n.Style.Height.Kind == SizeKind.Fixed)
            {
                n.MeasuredH = MathF.Max(0f, n.Style.Height.Value);
            }
            else if (n.Style.IsScrollArea && n.Style.Height.Kind != SizeKind.Fit)
            {
                n.MeasuredH = ClampSize(0f, n.Style.Height);
            }
            else
            {
                n.MeasuredH = ClampSize(n.ContentH, n.Style.Height);
            }
        }
    }

    private void Pass3bTopDownYAndPosition(WidgetStateStore states)
    {
        _nodes[0].FinalX = 0f;
        _nodes[0].FinalY = 0f;
        _nodes[0].FinalH = _viewportH;
        _nodes[0].FinalClipRect = new GpuClipRect(0f, 0f, _viewportW, _viewportH);

        for (int i = 0; i < _nodeCount; i++)
        {
            ref var n = ref _nodes[i];

            if (n.Style.IsScrollArea)
            {
                float maxScrollX = MathF.Max(0f, n.ContentW - n.FinalW);
                float maxScrollY = MathF.Max(0f, n.ContentH - n.FinalH);
                n.Style.ScrollX = Math.Clamp(n.Style.ScrollX, 0f, maxScrollX);
                n.Style.ScrollY = Math.Clamp(n.Style.ScrollY, 0f, maxScrollY);
                if (n.WidgetId != 0)
                {
                    int frame = states.TryGet(n.WidgetId, out var ws) ? ws.LastSeenFrame : 0;
                    ref var mutableWs = ref states.GetOrCreate(n.WidgetId, frame);
                    mutableWs.ScrollX = n.Style.ScrollX;
                    mutableWs.ScrollY = n.Style.ScrollY;
                    mutableWs.FloatValue = n.ContentH;
                }
            }

            if (n.FirstChild < 0) continue;

            float innerW = MathF.Max(0f, n.FinalW - n.Style.Padding.Horizontal);
            float innerH = MathF.Max(0f, n.FinalH - n.Style.Padding.Vertical);

            // Resolve child FinalH
            if (n.Style.Direction == LayoutDirection.Row)
            {
                for (int c = n.FirstChild; c >= 0; c = _nodes[c].NextSibling)
                {
                    ref var child = ref _nodes[c];
                    float refH = child.Style.Position == PositionMode.Absolute ? n.FinalH : innerH;
                    child.FinalH = child.Style.Height.Kind switch
                    {
                        SizeKind.Fixed => MathF.Max(0f, child.Style.Height.Value),
                        SizeKind.Percent => ClampSize(refH * child.Style.Height.Value, child.Style.Height),
                        SizeKind.Grow => ClampSize(refH, child.Style.Height),
                        _ => ClampSize(child.MeasuredH, child.Style.Height),
                    };
                }
            }
            else // Column
            {
                int flowCount = 0;
                float usedH = 0f;
                float totalWeight = 0f;

                for (int c = n.FirstChild; c >= 0; c = _nodes[c].NextSibling)
                {
                    ref var child = ref _nodes[c];
                    if (child.Style.Position == PositionMode.Absolute)
                    {
                        child.FinalH = child.Style.Height.Kind switch
                        {
                            SizeKind.Fixed => MathF.Max(0f, child.Style.Height.Value),
                            SizeKind.Percent => ClampSize(n.FinalH * child.Style.Height.Value, child.Style.Height),
                            _ => ClampSize(child.MeasuredH, child.Style.Height),
                        };
                        continue;
                    }

                    flowCount++;
                    if (child.Style.Height.Kind == SizeKind.Grow)
                    {
                        totalWeight += child.Style.Height.Weight > 0f ? child.Style.Height.Weight : 1f;
                    }
                    else
                    {
                        float h = child.Style.Height.Kind switch
                        {
                            SizeKind.Fixed => MathF.Max(0f, child.Style.Height.Value),
                            SizeKind.Percent => ClampSize(innerH * child.Style.Height.Value, child.Style.Height),
                            _ => ClampSize(child.MeasuredH, child.Style.Height),
                        };
                        child.FinalH = h;
                        usedH += h;
                    }
                }

                if (flowCount > 1)
                {
                    usedH += n.Style.Gap * (flowCount - 1);
                }

                float remainingH = MathF.Max(0f, innerH - usedH);
                if (totalWeight > 0f)
                {
                    for (int c = n.FirstChild; c >= 0; c = _nodes[c].NextSibling)
                    {
                        ref var child = ref _nodes[c];
                        if (child.Style.Position == PositionMode.Absolute) continue;
                        if (child.Style.Height.Kind == SizeKind.Grow)
                        {
                            float wt = child.Style.Height.Weight > 0f ? child.Style.Height.Weight : 1f;
                            child.FinalH = ClampSize(remainingH * (wt / totalWeight), child.Style.Height);
                        }
                    }
                }
            }

            // Position flow & absolute children
            int totalFlow = 0;
            float totalMainSize = 0f;
            for (int c = n.FirstChild; c >= 0; c = _nodes[c].NextSibling)
            {
                ref readonly var child = ref _nodes[c];
                if (child.Style.Position == PositionMode.Absolute) continue;
                totalFlow++;
                totalMainSize += n.Style.Direction == LayoutDirection.Row ? child.FinalW : child.FinalH;
            }
            if (totalFlow > 1 && n.Style.AlignMain != Align.SpaceBetween)
            {
                totalMainSize += n.Style.Gap * (totalFlow - 1);
            }

            float mainAvail = n.Style.Direction == LayoutDirection.Row ? innerW : innerH;
            float cursorMain = n.Style.AlignMain switch
            {
                Align.Center => MathF.Max(0f, (mainAvail - totalMainSize) * 0.5f),
                Align.End => MathF.Max(0f, mainAvail - totalMainSize),
                _ => 0f,
            };
            float spaceBetweenGap = (n.Style.AlignMain == Align.SpaceBetween && totalFlow > 1)
                ? MathF.Max(0f, (mainAvail - totalMainSize) / (totalFlow - 1))
                : n.Style.Gap;

            float originX = n.FinalX + n.Style.Padding.Left - n.Style.ScrollX;
            float originY = n.FinalY + n.Style.Padding.Top - n.Style.ScrollY;

            for (int c = n.FirstChild; c >= 0; c = _nodes[c].NextSibling)
            {
                ref var child = ref _nodes[c];
                if (child.Style.Position == PositionMode.Absolute)
                {
                    float ax = n.FinalX + child.Style.OffsetX;
                    float ay = n.FinalY + child.Style.OffsetY;
                    if (child.Style.ZLayer == ZLayer.Popup || child.Style.ZLayer == ZLayer.Tooltip)
                    {
                        ax = Math.Clamp(ax, 4f, MathF.Max(4f, _viewportW - child.FinalW - 4f));
                        ay = Math.Clamp(ay, 4f, MathF.Max(4f, _viewportH - child.FinalH - 4f));
                    }
                    child.FinalX = ax;
                    child.FinalY = ay;
                }
                else if (n.Style.Direction == LayoutDirection.Row)
                {
                    float crossOffset = n.Style.AlignCross switch
                    {
                        Align.Center => (innerH - child.FinalH) * 0.5f,
                        Align.End => innerH - child.FinalH,
                        _ => 0f,
                    };
                    child.FinalX = originX + cursorMain;
                    child.FinalY = originY + crossOffset;
                    cursorMain += child.FinalW + spaceBetweenGap;
                }
                else
                {
                    float crossOffset = n.Style.AlignCross switch
                    {
                        Align.Center => (innerW - child.FinalW) * 0.5f,
                        Align.End => innerW - child.FinalW,
                        _ => 0f,
                    };
                    child.FinalX = originX + crossOffset;
                    child.FinalY = originY + cursorMain;
                    cursorMain += child.FinalH + spaceBetweenGap;
                }

                var baseClip = (child.Style.ZLayer != n.Style.ZLayer && child.Style.ZLayer >= ZLayer.Floating)
                    ? new GpuClipRect(0f, 0f, _viewportW, _viewportH)
                    : n.FinalClipRect;

                child.FinalClipRect = child.Style.ClipContent
                    ? GpuClipRect.Intersect(baseClip, GpuClipRect.FromRect(child.FinalRect))
                    : baseClip;
            }
        }
    }

    private void EmitSubtree(
        int nodeIdx,
        ZLayer targetLayer,
        bool isRootOfLayer,
        DrawList drawList,
        HitTestCache hitTests,
        GlyphCache glyphs,
        ITextShaper shaper,
        float dpr)
    {
        ref readonly var n = ref _nodes[nodeIdx];
        bool ownLayerMatches = n.Style.ZLayer == targetLayer;

        bool pushedClip = false;
        if (ownLayerMatches)
        {
            if (n.Style.ClipContent)
            {
                drawList.PushClipRect(n.FinalClipRect.ToRect());
                pushedClip = true;
            }

            if (n.IsInteractive || n.BlocksPointer || n.WidgetId != 0)
            {
                hitTests.Record(new HitTestEntry
                {
                    WidgetId = n.WidgetId,
                    Bounds = n.FinalRect,
                    ClipRect = n.FinalClipRect,
                    Layer = targetLayer,
                    IsInteractive = n.IsInteractive,
                    BlocksPointer = n.BlocksPointer || targetLayer >= ZLayer.Popup,
                    Focusable = n.Focusable,
                    IsTextInput = n.IsTextInput,
                });
            }

            if (n.Style.ShadowBlur > 0f && !n.Style.ShadowColor.IsTransparent)
            {
                drawList.AddDropShadow(
                    n.FinalRect,
                    n.Style.ShadowColor,
                    n.Style.ShadowBlur,
                    n.Style.CornerRadii,
                    n.Style.ShadowOffset,
                    layer: targetLayer);
            }

            if (!n.Style.Background.IsTransparent || (n.Style.BorderWidth > 0f && !n.Style.BorderColor.IsTransparent))
            {
                drawList.AddRoundedRect(
                    n.FinalRect,
                    n.Style.Background,
                    n.Style.CornerRadii,
                    n.Style.BorderColor,
                    n.Style.BorderWidth,
                    layer: targetLayer);
            }

            if (n.Style.ImageTextureId != 0)
            {
                var tint = n.Style.ImageTint.Packed != 0 ? n.Style.ImageTint : Color32.White;
                drawList.AddImage(
                    n.FinalRect,
                    n.Style.ImageTextureId,
                    tint,
                    n.Style.ImageU0,
                    n.Style.ImageV0,
                    n.Style.ImageU1,
                    n.Style.ImageV1,
                    n.Style.CornerRadii,
                    layer: targetLayer);
            }

            if (n.TextLength > 0 && n.WrappedLineCount > 0)
            {
                EmitNodeText(in n, targetLayer, drawList, glyphs, shaper, dpr);
            }

            if (n.FirstPaintCmd >= 0)
            {
                EmitPaintCmds(in n, targetLayer, drawList, glyphs, shaper, dpr);
            }
        }

        for (int c = n.FirstChild; c >= 0; c = _nodes[c].NextSibling)
        {
            EmitSubtree(c, targetLayer, isRootOfLayer: false, drawList, hitTests, glyphs, shaper, dpr);
        }

        if (pushedClip)
        {
            drawList.PopClipRect();
        }
    }

    private void EmitNodeText(
        in LayoutNode n,
        ZLayer layer,
        DrawList drawList,
        GlyphCache glyphs,
        ITextShaper shaper,
        float dpr)
    {
        if (n.TextColor.IsTransparent) return;

        var text = _textChars.AsSpan(n.TextStart, n.TextLength);
        float innerX = n.FinalX + n.Style.Padding.Left;
        float innerW = MathF.Max(0f, n.FinalW - n.Style.Padding.Horizontal);
        float innerH = MathF.Max(0f, n.FinalH - n.Style.Padding.Vertical);
        float lineH = shaper.GetLineHeight(n.FontFamily, n.FontSize);
        float totalH = n.WrappedLineCount * lineH;
        float startY = n.FinalY + n.Style.Padding.Top
            + (n.VerticalCenterText ? (innerH - totalH) * 0.5f : 0f);

        if (n.Ellipsis && n.WrappedLineCount == 1)
        {
            ref readonly var line = ref _wrappedLines[n.WrappedLineStart];
            var lineSpan = text.Slice(line.Start, line.Length);
            Span<char> trunc = stackalloc char[256];
            trunc.Clear();
            int len = TextLayout.TruncateWithEllipsis(lineSpan, glyphs, shaper, n.FontFamily, n.FontSize, innerW, trunc);
            float w = TextLayout.MeasureLineWidth(trunc[..len], glyphs, shaper, n.FontFamily, n.FontSize);
            float lx = n.TextAlign switch
            {
                TextAlign.Center => innerX + MathF.Max(0f, (innerW - w) * 0.5f),
                TextAlign.Right => innerX + MathF.Max(0f, innerW - w),
                _ => innerX,
            };
            TextLayout.EmitSingleLine(drawList, glyphs, shaper, trunc[..len], new Vec2(lx, startY), n.FontFamily, n.FontSize, n.TextColor, dpr, layer: layer);
            return;
        }

        for (int li = 0; li < n.WrappedLineCount; li++)
        {
            ref readonly var line = ref _wrappedLines[n.WrappedLineStart + li];
            float ly = startY + li * lineH;
            if (ly > n.FinalClipRect.MaxY) break;
            if (ly + lineH < n.FinalClipRect.MinY) continue;

            float lx = n.TextAlign switch
            {
                TextAlign.Center => innerX + MathF.Max(0f, (innerW - line.Width) * 0.5f),
                TextAlign.Right => innerX + MathF.Max(0f, innerW - line.Width),
                _ => innerX,
            };

            TextLayout.EmitSingleLine(
                drawList,
                glyphs,
                shaper,
                text.Slice(line.Start, line.Length),
                new Vec2(lx, ly),
                n.FontFamily,
                n.FontSize,
                n.TextColor,
                dpr,
                layer: layer);
        }
    }

    private void EmitPaintCmds(
        in LayoutNode n,
        ZLayer layer,
        DrawList drawList,
        GlyphCache glyphs,
        ITextShaper shaper,
        float dpr)
    {
        float ox = n.FinalX;
        float oy = n.FinalY;
        int cmdIdx = n.FirstPaintCmd;

        while (cmdIdx >= 0)
        {
            ref readonly var cmd = ref _paintCmds[cmdIdx];
            switch (cmd.Type)
            {
                case PaintCmdType.RoundedRect:
                    drawList.AddRoundedRect(
                        new Rect(ox + cmd.X, oy + cmd.Y, cmd.W, cmd.H),
                        cmd.FillColor,
                        cmd.CornerRadii,
                        cmd.BorderColor,
                        cmd.BorderWidth,
                        layer: layer);
                    break;
                case PaintCmdType.DropShadow:
                    drawList.AddDropShadow(
                        new Rect(ox + cmd.X, oy + cmd.Y, cmd.W, cmd.H),
                        cmd.FillColor,
                        cmd.BlurRadius,
                        cmd.CornerRadii,
                        layer: layer);
                    break;
                case PaintCmdType.Line:
                    drawList.AddLine(
                        new Vec2(ox + cmd.X, oy + cmd.Y),
                        new Vec2(ox + cmd.W, oy + cmd.H),
                        cmd.FillColor,
                        cmd.Param0,
                        layer: layer);
                    break;
                case PaintCmdType.Circle:
                    drawList.AddCircle(
                        new Vec2(ox + cmd.X, oy + cmd.Y),
                        cmd.W,
                        cmd.FillColor,
                        cmd.BorderColor,
                        cmd.BorderWidth,
                        cmd.Param0,
                        layer: layer);
                    break;
                case PaintCmdType.Image:
                    drawList.AddImage(
                        new Rect(ox + cmd.X, oy + cmd.Y, cmd.W, cmd.H),
                        cmd.TextureId,
                        cmd.FillColor,
                        cmd.U0, cmd.V0, cmd.U1, cmd.V1,
                        cmd.CornerRadii,
                        layer: layer);
                    break;
                case PaintCmdType.Text:
                    if (cmd.TextLength > 0)
                    {
                        TextLayout.EmitSingleLine(
                            drawList,
                            glyphs,
                            shaper,
                            _textChars.AsSpan(cmd.TextStart, cmd.TextLength),
                            new Vec2(ox + cmd.X, oy + cmd.Y),
                            cmd.FontFamily,
                            cmd.FontSize,
                            cmd.FillColor,
                            dpr,
                            layer: layer);
                    }
                    break;
            }
            cmdIdx = cmd.NextCmd;
        }
    }

    private int AllocNode(in BoxStyle style, uint widgetId, bool isInteractive, bool blocksPointer, bool focusable)
    {
        if (_nodeCount == _nodes.Length)
        {
            Array.Resize(ref _nodes, _nodes.Length * 2);
        }

        int idx = _nodeCount++;
        var effectiveStyle = style;
        if (_stackDepth > 0)
        {
            var parentLayer = _nodes[_containerStack[_stackDepth - 1]].Style.ZLayer;
            if (parentLayer >= ZLayer.Floating && effectiveStyle.ZLayer == ZLayer.Content)
            {
                effectiveStyle.ZLayer = parentLayer;
            }
        }
        _nodes[idx] = new LayoutNode
        {
            Parent = -1,
            FirstChild = -1,
            LastChild = -1,
            NextSibling = -1,
            WidgetId = widgetId,
            IsInteractive = isInteractive,
            BlocksPointer = blocksPointer,
            Focusable = focusable,
            Style = effectiveStyle,
            FirstPaintCmd = -1,
            LastPaintCmd = -1,
        };
        return idx;
    }

    private void LinkToCurrentParent(int childIdx)
    {
        if (_stackDepth <= 0) return;
        int parentIdx = _containerStack[_stackDepth - 1];
        _nodes[childIdx].Parent = parentIdx;
        ref var parent = ref _nodes[parentIdx];
        if (parent.FirstChild < 0)
        {
            parent.FirstChild = childIdx;
            parent.LastChild = childIdx;
        }
        else
        {
            _nodes[parent.LastChild].NextSibling = childIdx;
            parent.LastChild = childIdx;
        }
    }

    private int AppendText(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty) return 0;
        if (_textCharCount + text.Length > _textChars.Length)
        {
            int newCap = _textChars.Length;
            while (newCap < _textCharCount + text.Length) newCap *= 2;
            Array.Resize(ref _textChars, newCap);
        }
        int start = _textCharCount;
        text.CopyTo(_textChars.AsSpan(start));
        _textCharCount += text.Length;
        return start;
    }

    private static float ClampSize(float value, in SizeSpec spec)
    {
        float v = value;
        if (v < spec.Min) v = spec.Min;
        if (v > spec.Max) v = spec.Max;
        return MathF.Max(0f, v);
    }

    private static float MeasureMaxLineWidth(ReadOnlySpan<char> text, GlyphCache glyphs, ITextShaper shaper, FontFamily family, float fontSize)
    {
        float maxW = 0f;
        int lineStart = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i == text.Length || text[i] == '\n')
            {
                int len = i - lineStart;
                if (len > 0 && text[lineStart + len - 1] == '\r') len--;
                float w = TextLayout.MeasureLineWidth(text.Slice(lineStart, len), glyphs, shaper, family, fontSize);
                if (w > maxW) maxW = w;
                lineStart = i + 1;
            }
        }
        return maxW;
    }
}

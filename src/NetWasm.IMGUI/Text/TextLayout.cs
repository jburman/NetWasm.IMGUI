using System;
using System.Text;
using NetWasm.IMGUI.Drawing;

namespace NetWasm.IMGUI.Text;

public enum TextAlign : byte
{
    Left = 0,
    Center = 1,
    Right = 2,
}

public struct WrappedLine
{
    public int Start;
    public int Length;
    public float Width;
    public bool EndedByNewline;
}

/// <summary>
/// Zero-allocation text measurement, word/hard-break wrapping, ellipsis truncation,
/// caret hit-testing, and physical-pixel-snapped glyph emission.
/// </summary>
public sealed class TextLayout
{
    private WrappedLine[] _scratchLines = new WrappedLine[64];

    public static float SnapToPhysicalPixel(float logicalCoord, float dpr)
    {
        if (dpr <= 0f) dpr = 1f;
        return MathF.Round(logicalCoord * dpr) / dpr;
    }

    public static float MeasureGlyphAdvance(
        GlyphCache cache,
        ITextShaper shaper,
        FontFamily family,
        float fontSize,
        uint codepoint)
    {
        if (codepoint == '\t')
        {
            shaper.TryGetGlyph(cache, family, fontSize, ' ', out var spaceMetric);
            return spaceMetric.AdvanceX * 4f;
        }
        if (codepoint < 32) return 0f;
        shaper.TryGetGlyph(cache, family, fontSize, codepoint, out var m);
        return m.AdvanceX;
    }

    public static float MeasureLineWidth(
        ReadOnlySpan<char> line,
        GlyphCache cache,
        ITextShaper shaper,
        FontFamily family,
        float fontSize)
    {
        float w = 0f;
        int i = 0;
        while (i < line.Length)
        {
            uint cp = DecodeNextCodepoint(line, ref i);
            if (cp == '\r' || cp == '\n') continue;
            w += MeasureGlyphAdvance(cache, shaper, family, fontSize, cp);
        }
        return w;
    }

    public Vec2 Measure(
        ReadOnlySpan<char> text,
        GlyphCache cache,
        ITextShaper shaper,
        FontFamily family,
        float fontSize,
        float maxWidth = float.PositiveInfinity,
        bool wordWrap = false)
    {
        int lineCount = Wrap(text, cache, shaper, family, fontSize, maxWidth, wordWrap, ref _scratchLines);
        float maxW = 0f;
        for (int i = 0; i < lineCount; i++)
        {
            if (_scratchLines[i].Width > maxW) maxW = _scratchLines[i].Width;
        }
        float lineH = shaper.GetLineHeight(family, fontSize);
        return new Vec2(maxW, MathF.Max(1, lineCount) * lineH);
    }

    public int Wrap(
        ReadOnlySpan<char> text,
        GlyphCache cache,
        ITextShaper shaper,
        FontFamily family,
        float fontSize,
        float maxWidth,
        bool wordWrap,
        ref WrappedLine[] lines) =>
        Wrap(text, cache, shaper, family, fontSize, maxWidth, wordWrap, ref lines, 0);

    public int Wrap(
        ReadOnlySpan<char> text,
        GlyphCache cache,
        ITextShaper shaper,
        FontFamily family,
        float fontSize,
        float maxWidth,
        bool wordWrap,
        ref WrappedLine[] lines,
        int startOffset)
    {
        int count = 0;
        if (text.IsEmpty)
        {
            AppendLine(ref lines, startOffset, ref count, new WrappedLine { Start = 0, Length = 0, Width = 0f, EndedByNewline = false });
            return count;
        }

        bool canWrap = wordWrap && !float.IsInfinity(maxWidth) && maxWidth > 0f;
        int lineStart = 0;
        float lineWidth = 0f;
        int lastBreakPos = -1;

        int i = 0;
        while (i < text.Length)
        {
            int charStart = i;
            char c = text[i];

            if (c == '\r')
            {
                int len = charStart - lineStart;
                AppendLine(ref lines, startOffset, ref count, new WrappedLine { Start = lineStart, Length = len, Width = lineWidth, EndedByNewline = true });
                i++;
                if (i < text.Length && text[i] == '\n') i++;
                lineStart = i;
                lineWidth = 0f;
                lastBreakPos = -1;
                continue;
            }

            if (c == '\n')
            {
                int len = charStart - lineStart;
                AppendLine(ref lines, startOffset, ref count, new WrappedLine { Start = lineStart, Length = len, Width = lineWidth, EndedByNewline = true });
                i++;
                lineStart = i;
                lineWidth = 0f;
                lastBreakPos = -1;
                continue;
            }

            uint cp = DecodeNextCodepoint(text, ref i);
            float adv = MeasureGlyphAdvance(cache, shaper, family, fontSize, cp);

            if (canWrap && lineWidth + adv > maxWidth && charStart > lineStart)
            {
                if (lastBreakPos > lineStart)
                {
                    int trimLen = lastBreakPos - lineStart;
                    float w = MeasureLineWidth(text.Slice(lineStart, trimLen), cache, shaper, family, fontSize);
                    AppendLine(ref lines, startOffset, ref count, new WrappedLine { Start = lineStart, Length = trimLen, Width = w, EndedByNewline = false });
                    lineStart = lastBreakPos;
                    while (lineStart < charStart && text[lineStart] == ' ') lineStart++;
                    lineWidth = MeasureLineWidth(text.Slice(lineStart, charStart - lineStart), cache, shaper, family, fontSize) + adv;
                    lastBreakPos = -1;
                }
                else
                {
                    AppendLine(ref lines, startOffset, ref count, new WrappedLine { Start = lineStart, Length = charStart - lineStart, Width = lineWidth, EndedByNewline = false });
                    lineStart = charStart;
                    lineWidth = adv;
                    lastBreakPos = -1;
                }
            }
            else
            {
                lineWidth += adv;
            }

            if (cp == ' ' || cp == '\t')
            {
                lastBreakPos = i;
            }
        }

        AppendLine(ref lines, startOffset, ref count, new WrappedLine
        {
            Start = lineStart,
            Length = text.Length - lineStart,
            Width = lineWidth,
            EndedByNewline = false,
        });

        return count;
    }

    public static int TruncateWithEllipsis(
        ReadOnlySpan<char> text,
        GlyphCache cache,
        ITextShaper shaper,
        FontFamily family,
        float fontSize,
        float maxWidth,
        Span<char> dest)
    {
        float fullW = MeasureLineWidth(text, cache, shaper, family, fontSize);
        if (fullW <= maxWidth)
        {
            int copy = Math.Min(text.Length, dest.Length);
            text[..copy].CopyTo(dest);
            return copy;
        }

        float dotW = MeasureGlyphAdvance(cache, shaper, family, fontSize, '.');
        float ellipsisW = dotW * 3f;
        float budget = MathF.Max(0f, maxWidth - ellipsisW);

        float w = 0f;
        int fitLen = 0;
        int i = 0;
        while (i < text.Length)
        {
            int prev = i;
            uint cp = DecodeNextCodepoint(text, ref i);
            float adv = MeasureGlyphAdvance(cache, shaper, family, fontSize, cp);
            if (w + adv > budget) break;
            w += adv;
            fitLen = i;
            if (prev == i) break;
        }

        int outLen = Math.Min(fitLen, Math.Max(0, dest.Length - 3));
        text[..outLen].CopyTo(dest);
        if (outLen + 3 <= dest.Length)
        {
            dest[outLen++] = '.';
            dest[outLen++] = '.';
            dest[outLen++] = '.';
        }
        return outLen;
    }

    public static int HitTestCaret(
        ReadOnlySpan<char> line,
        GlyphCache cache,
        ITextShaper shaper,
        FontFamily family,
        float fontSize,
        float localX)
    {
        if (localX <= 0f || line.IsEmpty) return 0;

        float x = 0f;
        int i = 0;
        while (i < line.Length)
        {
            int charStart = i;
            uint cp = DecodeNextCodepoint(line, ref i);
            float adv = MeasureGlyphAdvance(cache, shaper, family, fontSize, cp);
            if (localX < x + adv * 0.5f)
            {
                return charStart;
            }
            x += adv;
        }
        return line.Length;
    }

    public static float GetCaretX(
        ReadOnlySpan<char> line,
        GlyphCache cache,
        ITextShaper shaper,
        FontFamily family,
        float fontSize,
        int charIndex)
    {
        int clamped = Math.Clamp(charIndex, 0, line.Length);
        return MeasureLineWidth(line[..clamped], cache, shaper, family, fontSize);
    }

    public static void EmitSingleLine(
        DrawList drawList,
        GlyphCache cache,
        ITextShaper shaper,
        ReadOnlySpan<char> text,
        Vec2 origin,
        FontFamily family,
        float fontSize,
        Color32 color,
        float dpr,
        ushort? clipIndex = null,
        ZLayer? layer = null)
    {
        if (text.IsEmpty || color.IsTransparent) return;

        float ascent = shaper.GetAscent(family, fontSize);
        float penX = SnapToPhysicalPixel(origin.X, dpr);
        float baselineY = SnapToPhysicalPixel(origin.Y + ascent, dpr);

        int i = 0;
        while (i < text.Length)
        {
            uint cp = DecodeNextCodepoint(text, ref i);
            if (cp == '\r' || cp == '\n') continue;
            if (cp == '\t')
            {
                penX += MeasureGlyphAdvance(cache, shaper, family, fontSize, '\t');
                continue;
            }

            if (shaper.TryGetGlyph(cache, family, fontSize, cp, out var m))
            {
                if (m.Width > 0f && m.Height > 0f)
                {
                    float gx = SnapToPhysicalPixel(penX + m.BearingX, dpr);
                    float gy = SnapToPhysicalPixel(baselineY - m.BearingY, dpr);
                    drawList.AddGlyph(new Rect(gx, gy, m.Width, m.Height), m.U0, m.V0, m.U1, m.V1, color, clipIndex, layer);
                }
            }
            penX += m.AdvanceX;
        }
    }

    public void EmitAligned(
        DrawList drawList,
        GlyphCache cache,
        ITextShaper shaper,
        ReadOnlySpan<char> text,
        Rect box,
        FontFamily family,
        float fontSize,
        Color32 color,
        TextAlign align,
        bool wordWrap,
        bool verticalCenter,
        float dpr,
        ushort? clipIndex = null,
        ZLayer? layer = null)
    {
        if (text.IsEmpty || color.IsTransparent || box.Width <= 0f) return;

        int lineCount = Wrap(text, cache, shaper, family, fontSize, box.Width, wordWrap, ref _scratchLines);
        float lineH = shaper.GetLineHeight(family, fontSize);
        float totalH = lineCount * lineH;
        float startY = verticalCenter ? box.Y + MathF.Max(0f, (box.Height - totalH) * 0.5f) : box.Y;

        for (int li = 0; li < lineCount; li++)
        {
            ref readonly var line = ref _scratchLines[li];
            float lineY = startY + li * lineH;
            if (lineY > box.Bottom) break;
            if (lineY + lineH < box.Y) continue;

            float lineX = align switch
            {
                TextAlign.Center => box.X + MathF.Max(0f, (box.Width - line.Width) * 0.5f),
                TextAlign.Right => box.X + MathF.Max(0f, box.Width - line.Width),
                _ => box.X,
            };

            EmitSingleLine(
                drawList,
                cache,
                shaper,
                text.Slice(line.Start, line.Length),
                new Vec2(lineX, lineY),
                family,
                fontSize,
                color,
                dpr,
                clipIndex,
                layer);
        }
    }

    public static uint DecodeNextCodepoint(ReadOnlySpan<char> text, ref int index)
    {
        char c = text[index++];
        if (char.IsHighSurrogate(c) && index < text.Length && char.IsLowSurrogate(text[index]))
        {
            char low = text[index++];
            return (uint)char.ConvertToUtf32(c, low);
        }
        return c;
    }

    private static void AppendLine(ref WrappedLine[] lines, int startOffset, ref int count, WrappedLine line)
    {
        int writeIdx = startOffset + count;
        if (writeIdx >= lines.Length)
        {
            Array.Resize(ref lines, Math.Max(lines.Length * 2, writeIdx + 16));
        }
        lines[writeIdx] = line;
        count++;
    }
}

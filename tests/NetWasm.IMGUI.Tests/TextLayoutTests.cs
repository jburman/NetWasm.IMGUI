using System;
using NetWasm.IMGUI.Drawing;
using NetWasm.IMGUI.Text;
using Xunit;

namespace NetWasm.IMGUI.Tests;

public class TextLayoutTests
{
    private static GlyphCache CreateMonospaceCache(float fontSize = 16f, float charWidth = 10f)
    {
        var cache = new GlyphCache();
        for (uint cp = 32; cp <= 126; cp++)
        {
            cache.Put(FontFamily.Mono, fontSize, new GlyphMetric
            {
                Codepoint = cp,
                U0 = 0.01f,
                V0 = 0.01f,
                U1 = 0.02f,
                V1 = 0.02f,
                AdvanceX = charWidth,
                BearingX = 0f,
                BearingY = 12f,
                Width = 8f,
                Height = 14f,
            });
        }
        return cache;
    }

    [Fact]
    public void MeasureAndWrapHandlesWordBreaksNewlinesAndLongWords()
    {
        var cache = CreateMonospaceCache(fontSize: 16f, charWidth: 10f);
        var layout = new TextLayout();
        var shaper = DefaultTextShaper.Instance;
        var lines = new WrappedLine[16];

        // "Hello world\nSuperlongword" with maxWidth = 75 (7 chars max per line)
        ReadOnlySpan<char> text = "Hello world\nSuperlongword".AsSpan();
        int count = layout.Wrap(text, cache, shaper, FontFamily.Mono, 16f, 75f, wordWrap: true, ref lines);

        Assert.Equal(4, count);
        Assert.Equal("Hello ", text.Slice(lines[0].Start, lines[0].Length).ToString());
        Assert.Equal("world", text.Slice(lines[1].Start, lines[1].Length).ToString());
        Assert.True(lines[1].EndedByNewline);
        Assert.Equal("Superlo", text.Slice(lines[2].Start, lines[2].Length).ToString());
        Assert.Equal("ngword", text.Slice(lines[3].Start, lines[3].Length).ToString());
    }

    [Fact]
    public void TruncateWithEllipsisFitsWithinMaxWidth()
    {
        var cache = CreateMonospaceCache(fontSize: 16f, charWidth: 10f);
        var shaper = DefaultTextShaper.Instance;
        Span<char> dest = stackalloc char[32];
        dest.Clear();

        int len = TextLayout.TruncateWithEllipsis("HelloWorld".AsSpan(), cache, shaper, FontFamily.Mono, 16f, 70f, dest);
        string result = dest[..len].ToString();

        Assert.Equal("Hell...", result);
        Assert.True(TextLayout.MeasureLineWidth(dest[..len], cache, shaper, FontFamily.Mono, 16f) <= 70f);
    }

    [Fact]
    public void CaretHitTestAndGetCaretXRoundTrip()
    {
        var cache = CreateMonospaceCache(fontSize: 16f, charWidth: 10f);
        var shaper = DefaultTextShaper.Instance;
        ReadOnlySpan<char> line = "abcdef".AsSpan();

        Assert.Equal(0, TextLayout.HitTestCaret(line, cache, shaper, FontFamily.Mono, 16f, 2f));
        Assert.Equal(3, TextLayout.HitTestCaret(line, cache, shaper, FontFamily.Mono, 16f, 29f));
        Assert.Equal(6, TextLayout.HitTestCaret(line, cache, shaper, FontFamily.Mono, 16f, 200f));

        Assert.Equal(30f, TextLayout.GetCaretX(line, cache, shaper, FontFamily.Mono, 16f, 3));
    }

    [Fact]
    public void EmitSingleLineSnapsGlyphsToPhysicalPixels()
    {
        var cache = CreateMonospaceCache(fontSize: 16f, charWidth: 10f);
        var shaper = DefaultTextShaper.Instance;
        var list = new DrawList();
        list.Reset(800, 600);

        TextLayout.EmitSingleLine(
            list,
            cache,
            shaper,
            "AB".AsSpan(),
            new Vec2(10.3f, 20.3f),
            FontFamily.Mono,
            16f,
            Color32.White,
            dpr: 2f);

        list.BuildMergedBuffers();
        Assert.Equal(2, list.MergedPrimitives.Length);
        // At dpr=2, 10.3 snaps to 10.5 (21/2)
        Assert.Equal(10.5f, list.MergedPrimitives[0].X);
        Assert.Equal(20.5f, list.MergedPrimitives[1].X);
    }
}

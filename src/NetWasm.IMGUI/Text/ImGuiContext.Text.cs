using System;
using NetWasm.IMGUI.Text;

namespace NetWasm.IMGUI.Context;

public sealed partial class ImGuiContext
{
    public GlyphCache Glyphs { get; } = new();
    public ITextShaper Shaper { get; set; } = DefaultTextShaper.Instance;
    public TextLayout TextLayout { get; } = new();

    public void PrewarmDefaultFonts()
    {
        Glyphs.PrewarmAscii(FontFamily.Sans, Theme.DefaultFontSize);
        Glyphs.PrewarmAscii(FontFamily.Sans, 12f);
        Glyphs.PrewarmAscii(FontFamily.Sans, 16f);
        Glyphs.PrewarmAscii(FontFamily.Sans, 18f);
        Glyphs.PrewarmAscii(FontFamily.Mono, Theme.DefaultFontSize);
    }

    public Vec2 MeasureText(ReadOnlySpan<char> text, float fontSize = 0f, FontFamily family = FontFamily.Sans, float maxWidth = float.PositiveInfinity, bool wordWrap = false)
    {
        float size = fontSize > 0f ? fontSize : Theme.DefaultFontSize;
        return TextLayout.Measure(text, Glyphs, Shaper, family, size, maxWidth, wordWrap);
    }
}

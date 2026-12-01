namespace NetWasm.IMGUI.Text;

/// <summary>
/// Abstraction boundary for text shaping &amp; glyph metric resolution.
/// Allows swapping the default Latin/Unicode codepoint shaper for HarfBuzz later.
/// </summary>
public interface ITextShaper
{
    float GetLineHeight(FontFamily family, float fontSize);
    float GetAscent(FontFamily family, float fontSize);
    float GetFallbackAdvance(FontFamily family, float fontSize);
    bool TryGetGlyph(GlyphCache cache, FontFamily family, float fontSize, uint codepoint, out GlyphMetric metric);
}

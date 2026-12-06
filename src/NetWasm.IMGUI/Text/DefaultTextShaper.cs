using System;

namespace NetWasm.IMGUI.Text;

/// <summary>Default codepoint-based shaper for Latin/Unicode UI and monospace text.</summary>
public sealed class DefaultTextShaper : ITextShaper
{
    public static readonly DefaultTextShaper Instance = new();

    public float GetLineHeight(FontFamily family, float fontSize) =>
        MathF.Round(fontSize * 1.38f);

    public float GetAscent(FontFamily family, float fontSize)
    {
        // Distribute leading evenly above/below the cap-height (~0.72 * fontSize)
        // so single-line text sits optically centered inside line boxes and controls.
        float lineH = GetLineHeight(family, fontSize);
        float capHeight = fontSize * 0.72f;
        return (lineH + capHeight) * 0.5f;
    }

    public float GetFallbackAdvance(FontFamily family, float fontSize) =>
        family == FontFamily.Mono ? fontSize * 0.60f : fontSize * 0.52f;

    public bool TryGetGlyph(GlyphCache cache, FontFamily family, float fontSize, uint codepoint, out GlyphMetric metric)
    {
        if (cache.TryGet(family, fontSize, codepoint, out metric))
        {
            return true;
        }

        if (codepoint >= 32 && codepoint != 127)
        {
            cache.EnqueueMissing(family, fontSize, codepoint);
        }

        metric = new GlyphMetric
        {
            Codepoint = codepoint,
            AdvanceX = codepoint == '\t' ? GetFallbackAdvance(family, fontSize) * 4f : GetFallbackAdvance(family, fontSize),
        };
        return false;
    }
}

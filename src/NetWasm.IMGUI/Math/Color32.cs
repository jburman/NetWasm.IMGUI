using System;
using System.Runtime.InteropServices;

namespace NetWasm.IMGUI;

/// <summary>
/// 32-bit sRGB color packed as little-endian 0xAABBGGRR (memory byte order [R, G, B, A]),
/// matching WGSL unpack4x8unorm(packed) directly with zero swizzling.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct Color32 : IEquatable<Color32>
{
    public readonly uint Packed;

    public Color32(uint packed)
    {
        Packed = packed;
    }

    public Color32(byte r, byte g, byte b, byte a = 255)
    {
        Packed = (uint)r | ((uint)g << 8) | ((uint)b << 16) | ((uint)a << 24);
    }

    public byte R => (byte)(Packed & 0xFF);
    public byte G => (byte)((Packed >> 8) & 0xFF);
    public byte B => (byte)((Packed >> 16) & 0xFF);
    public byte A => (byte)((Packed >> 24) & 0xFF);

    public bool IsTransparent => (Packed >> 24) == 0;

    public static Color32 FromRgba(byte r, byte g, byte b, byte a = 255) => new(r, g, b, a);

    public static Color32 FromHex(uint rgbHex, byte alpha = 255)
    {
        byte r = (byte)((rgbHex >> 16) & 0xFF);
        byte g = (byte)((rgbHex >> 8) & 0xFF);
        byte b = (byte)(rgbHex & 0xFF);
        return new Color32(r, g, b, alpha);
    }

    public Color32 WithAlpha(byte alpha) => new((Packed & 0x00FFFFFFu) | ((uint)alpha << 24));

    public Color32 WithAlphaScale(float factor)
    {
        int a = (int)MathF.Round(A * Math.Clamp(factor, 0f, 1f));
        return WithAlpha((byte)Math.Clamp(a, 0, 255));
    }

    public static Color32 Lerp(Color32 a, Color32 b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        byte r = (byte)MathF.Round(a.R + (b.R - a.R) * t);
        byte g = (byte)MathF.Round(a.G + (b.G - a.G) * t);
        byte bl = (byte)MathF.Round(a.B + (b.B - a.B) * t);
        byte al = (byte)MathF.Round(a.A + (b.A - a.A) * t);
        return new Color32(r, g, bl, al);
    }

    public static implicit operator uint(Color32 c) => c.Packed;
    public static bool operator ==(Color32 a, Color32 b) => a.Packed == b.Packed;
    public static bool operator !=(Color32 a, Color32 b) => a.Packed != b.Packed;

    public bool Equals(Color32 other) => Packed == other.Packed;
    public override bool Equals(object? obj) => obj is Color32 other && Equals(other);
    public override int GetHashCode() => (int)Packed;

    public static readonly Color32 Transparent = new(0, 0, 0, 0);
    public static readonly Color32 Black = new(0, 0, 0, 255);
    public static readonly Color32 White = new(255, 255, 255, 255);
    public static readonly Color32 Red = new(239, 68, 68, 255);
    public static readonly Color32 Green = new(34, 197, 94, 255);
    public static readonly Color32 Blue = new(59, 130, 246, 255);
    public static readonly Color32 Yellow = new(250, 204, 21, 255);
    public static readonly Color32 Cyan = new(34, 211, 238, 255);
    public static readonly Color32 Magenta = new(232, 121, 249, 255);
    public static readonly Color32 Gray = new(148, 163, 184, 255);
}

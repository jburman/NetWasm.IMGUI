namespace NetWasm.IMGUI.Layout;

public enum SizeKind : byte
{
    Fit = 0,
    Fixed = 1,
    Grow = 2,
    Percent = 3,
}

/// <summary>Flex sizing specification for layout width or height.</summary>
public struct SizeSpec
{
    public SizeKind Kind;
    public float Value;
    public float Min;
    public float Max;
    public float Weight;

    public static SizeSpec Fixed(float px) => new()
    {
        Kind = SizeKind.Fixed,
        Value = px,
        Min = px,
        Max = px,
        Weight = 0f,
    };

    public static SizeSpec Fit(float min = 0f, float max = float.PositiveInfinity) => new()
    {
        Kind = SizeKind.Fit,
        Value = 0f,
        Min = min,
        Max = max,
        Weight = 0f,
    };

    public static SizeSpec Grow(float weight = 1f, float min = 0f, float max = float.PositiveInfinity) => new()
    {
        Kind = SizeKind.Grow,
        Value = 0f,
        Min = min,
        Max = max,
        Weight = weight > 0f ? weight : 1f,
    };

    public static SizeSpec Percent(float fraction, float min = 0f, float max = float.PositiveInfinity) => new()
    {
        Kind = SizeKind.Percent,
        Value = fraction,
        Min = min,
        Max = max,
        Weight = 0f,
    };

    public static implicit operator SizeSpec(float fixedPx) => Fixed(fixedPx);
    public static implicit operator SizeSpec(int fixedPx) => Fixed(fixedPx);
}

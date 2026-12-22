namespace AxisCurves.Core;

/// <summary>
/// Plot geometry shared by the curve editor: node positions, the live marker and the dead-zone plateau.
/// The editor control draws the same nine-node curve the response uses (<see cref="AxisCurve"/>); these
/// helpers keep the arithmetic out of the WPF control so it can be tested on any platform.
/// </summary>
public static class CurveMath
{
    public const int PointCount = AxisCurve.PointCount;
    public const int AxisMax = AxisCurve.AxisMax;

    /// <summary>Curve mode of the editor in which the nine nodes can be dragged.</summary>
    public const int UserCurve = 4;

    public static int[] LinearPoints() => AxisCurve.LinearPoints();

    public static bool SamePoints(int[]? left, int[]? right) => AxisCurve.SamePoints(left, right);

    /// <summary>Response shapes of the fixed curve modes 1..3 (squared, square root, smoothstep); other modes are linear.</summary>
    public static float CurveShape(float x, int type) => type switch
    {
        1 => x * x,
        2 => (float)Math.Sqrt(x),
        3 => x * x * (3f - 2f * x),
        _ => x,
    };

    /// <summary>Fraction of the horizontal axis taken by a dead zone of <paramref name="percent"/>.</summary>
    public static float DeadzoneRatio(int span, int percent)
        => span > 0 ? (span * percent / 100) / (float)span : percent / 100f;

    /// <summary>Normalized plot coordinates of node <paramref name="index"/>.</summary>
    public static (float X, float Y) CurveNodeNormalized(int index, int value, float deadzoneRatio)
    {
        float x = deadzoneRatio + (1f - deadzoneRatio) * index / (PointCount - 1);
        return (x, value / (float)AxisMax);
    }

    /// <summary>
    /// Normalized live-marker position: x from the raw value relative to <paramref name="zero"/> over
    /// <paramref name="span"/>, y from the curve output. Null when the span is not usable.
    /// </summary>
    public static (float X, float Y)? MarkerNormalized(int raw, int zero, int span, int axis)
    {
        if (span <= 0) return null;
        float x = (raw - zero) / (float)span;
        float y = axis / (float)AxisMax;
        return (Math.Max(0f, Math.Min(1f, x)), Math.Max(0f, Math.Min(1f, y)));
    }
}

namespace AxisCurves.Core;

/// <summary>
/// Nine-point response curve, the same shape the Racing Pedals page uses:
/// node i sits at x = i / 8 and holds a value 0..65535; the response between
/// nodes is a straight line, so what the editor draws is exactly what is applied.
/// </summary>
public static class AxisCurve
{
    public const int PointCount = 9;
    public const int AxisMax = 65535;

    public static int[] LinearPoints()
    {
        var points = new int[PointCount];
        for (int i = 0; i < points.Length; i++)
            points[i] = (i * AxisMax + (PointCount - 1) / 2) / (PointCount - 1);
        return points;
    }

    public static bool IsValid(int[]? points)
    {
        if (points is null || points.Length != PointCount) return false;
        foreach (int p in points)
            if (p < 0 || p > AxisMax) return false;
        return true;
    }

    /// <summary>Returns a private copy: wrong length becomes linear, values are clamped.</summary>
    public static int[] Sanitize(int[]? points)
    {
        if (points is null || points.Length != PointCount) return LinearPoints();
        var copy = new int[PointCount];
        for (int i = 0; i < copy.Length; i++)
            copy[i] = Math.Clamp(points[i], 0, AxisMax);
        return copy;
    }

    public static bool SamePoints(int[]? left, int[]? right)
    {
        if (left is null || right is null || left.Length != PointCount || right.Length != PointCount)
            return false;
        for (int i = 0; i < PointCount; i++)
            if (left[i] != right[i]) return false;
        return true;
    }

    /// <summary>Piecewise-linear response: input x in 0..1, output in 0..1.</summary>
    public static double Evaluate(int[] points, double x)
    {
        if (points.Length != PointCount) points = LinearPoints();
        if (double.IsNaN(x)) x = 0;
        x = Math.Clamp(x, 0.0, 1.0);
        double scaled = x * (PointCount - 1);
        int index = (int)Math.Floor(scaled);
        if (index >= PointCount - 1) return points[PointCount - 1] / (double)AxisMax;
        double t = scaled - index;
        double y = points[index] + (points[index + 1] - points[index]) * t;
        return Math.Clamp(y / AxisMax, 0.0, 1.0);
    }

    /// <summary>Samples any function on 0..1 into the nine nodes.</summary>
    public static int[] FromFunction(Func<double, double> function)
    {
        ArgumentNullException.ThrowIfNull(function);
        var points = new int[PointCount];
        for (int i = 0; i < points.Length; i++)
        {
            double y = function(i / (double)(PointCount - 1));
            points[i] = (int)Math.Round(Math.Clamp(y, 0.0, 1.0) * AxisMax, MidpointRounding.AwayFromZero);
        }

        points[0] = Math.Clamp(points[0], 0, AxisMax);
        return points;
    }

    /// <summary>y = x^gamma. gamma &gt; 1: gentle start (progressive); gamma &lt; 1: strong start.</summary>
    public static int[] FromGamma(double gamma)
    {
        if (double.IsNaN(gamma) || gamma <= 0) gamma = 1;
        return FromFunction(x => Math.Pow(x, gamma));
    }

    /// <summary>Blend of linear and smoothstep. strength 0 = linear, 1 = full S-curve.</summary>
    public static int[] FromSCurve(double strength)
    {
        strength = double.IsNaN(strength) ? 0 : Math.Clamp(strength, 0.0, 1.0);
        return FromFunction(x => x + strength * (x * x * (3.0 - 2.0 * x) - x));
    }
}

/// <summary>Built-in curve shapes offered as one-click tiles.</summary>
public static class AxisCurvePresets
{
    public sealed record Preset(string Id, int[] Points);

    public static IReadOnlyList<Preset> BuiltIn { get; } =
    [
        new("linear", AxisCurve.LinearPoints()),
        new("soft", AxisCurve.FromGamma(1.5)),
        new("progressive", AxisCurve.FromGamma(2.2)),
        new("sharp", AxisCurve.FromGamma(0.7)),
        new("scurve", AxisCurve.FromSCurve(0.85)),
        new("threshold", AxisCurve.FromFunction(x => Math.Pow(x, 0.45))),
    ];

    public static int[]? PointsFor(string id)
    {
        foreach (Preset p in BuiltIn)
            if (p.Id == id) return (int[])p.Points.Clone();
        return null;
    }
}

using AxisCurves.Core;

namespace AxisCurves.Core.Tests;

public class AxisCurveTests
{
    [Fact]
    public void LinearPoints_AreEvenlySpacedFromZeroToMax()
    {
        int[] p = AxisCurve.LinearPoints();

        Assert.Equal(AxisCurve.PointCount, p.Length);
        Assert.Equal(0, p[0]);
        Assert.Equal(AxisCurve.AxisMax, p[8]);
        Assert.Equal(32768, p[4]);
    }

    [Fact]
    public void Evaluate_Linear_ReturnsInput()
    {
        int[] p = AxisCurve.LinearPoints();

        Assert.Equal(0.0, AxisCurve.Evaluate(p, 0.0), 6);
        Assert.Equal(0.25, AxisCurve.Evaluate(p, 0.25), 4);
        Assert.Equal(0.7, AxisCurve.Evaluate(p, 0.7), 4);
        Assert.Equal(1.0, AxisCurve.Evaluate(p, 1.0), 6);
    }

    [Fact]
    public void Evaluate_InterpolatesBetweenNodes()
    {
        int[] p = [0, 0, 0, 0, 0, 0, 0, 0, 65535];

        // Only the last segment rises: halfway between node 7 (x=0.875) and node 8 (x=1.0).
        Assert.Equal(0.0, AxisCurve.Evaluate(p, 0.875), 6);
        Assert.Equal(0.5, AxisCurve.Evaluate(p, 0.9375), 4);
        Assert.Equal(1.0, AxisCurve.Evaluate(p, 1.0), 6);
    }

    [Fact]
    public void Evaluate_ClampsOutOfRangeAndNaN()
    {
        int[] p = AxisCurve.LinearPoints();

        Assert.Equal(0.0, AxisCurve.Evaluate(p, -3.0), 6);
        Assert.Equal(1.0, AxisCurve.Evaluate(p, 7.0), 6);
        Assert.Equal(0.0, AxisCurve.Evaluate(p, double.NaN), 6);
    }

    [Fact]
    public void FromGamma_Progressive_StaysBelowLinearInTheMiddle()
    {
        int[] p = AxisCurve.FromGamma(2.0);

        Assert.Equal(0, p[0]);
        Assert.Equal(AxisCurve.AxisMax, p[8]);
        Assert.True(p[4] < AxisCurve.LinearPoints()[4]);
        Assert.InRange(p[4], 16383, 16385);
    }

    [Fact]
    public void FromGamma_Sharp_StaysAboveLinearInTheMiddle()
    {
        int[] p = AxisCurve.FromGamma(0.5);

        Assert.True(p[4] > AxisCurve.LinearPoints()[4]);
    }

    [Fact]
    public void FromGamma_InvalidValue_FallsBackToLinear()
    {
        Assert.True(AxisCurve.SamePoints(AxisCurve.LinearPoints(), AxisCurve.FromGamma(0)));
        Assert.True(AxisCurve.SamePoints(AxisCurve.LinearPoints(), AxisCurve.FromGamma(double.NaN)));
    }

    [Fact]
    public void FromSCurve_ZeroStrengthIsLinear_FullStrengthIsSymmetric()
    {
        Assert.True(AxisCurve.SamePoints(AxisCurve.LinearPoints(), AxisCurve.FromSCurve(0)));

        int[] s = AxisCurve.FromSCurve(1.0);
        Assert.InRange(AxisCurve.AxisMax - s[6], s[2] - 2, s[2] + 2);
        Assert.True(s[2] < AxisCurve.LinearPoints()[2]);
        Assert.True(s[6] > AxisCurve.LinearPoints()[6]);
    }

    [Fact]
    public void BuiltInPresets_AreValidAndNeverDecrease()
    {
        Assert.True(AxisCurvePresets.BuiltIn.Count >= 5);
        foreach (AxisCurvePresets.Preset preset in AxisCurvePresets.BuiltIn)
        {
            Assert.True(AxisCurve.IsValid(preset.Points));
            Assert.Equal(0, preset.Points[0]);
            Assert.Equal(AxisCurve.AxisMax, preset.Points[8]);
            for (int i = 1; i < preset.Points.Length; i++)
                Assert.True(preset.Points[i] >= preset.Points[i - 1]);
        }
    }

    [Fact]
    public void PointsFor_ReturnsACopy()
    {
        int[]? a = AxisCurvePresets.PointsFor("progressive");
        Assert.NotNull(a);
        a![3] = 1;

        int[]? b = AxisCurvePresets.PointsFor("progressive");
        Assert.NotEqual(1, b![3]);
        Assert.Null(AxisCurvePresets.PointsFor("nope"));
    }

    [Fact]
    public void Sanitize_FixesLengthAndRange()
    {
        Assert.True(AxisCurve.SamePoints(AxisCurve.LinearPoints(), AxisCurve.Sanitize(null)));
        Assert.True(AxisCurve.SamePoints(AxisCurve.LinearPoints(), AxisCurve.Sanitize([1, 2, 3])));

        int[] clamped = AxisCurve.Sanitize([-5, 0, 0, 0, 0, 0, 0, 0, 99999]);
        Assert.Equal(0, clamped[0]);
        Assert.Equal(AxisCurve.AxisMax, clamped[8]);
        Assert.True(AxisCurve.IsValid(clamped));
    }

    [Fact]
    public void IsValid_RejectsBadInput()
    {
        Assert.False(AxisCurve.IsValid(null));
        Assert.False(AxisCurve.IsValid([0, 1]));
        Assert.False(AxisCurve.IsValid([0, 0, 0, 0, 0, 0, 0, 0, 70000]));
        Assert.True(AxisCurve.IsValid(AxisCurve.LinearPoints()));
    }
}

using AxisCurves.Core;

namespace AxisCurves.Core.Tests;

public class CurveMathTests
{
    [Fact]
    public void Constants_MatchTheCurveModel()
    {
        Assert.Equal(9, CurveMath.PointCount);
        Assert.Equal(65535, CurveMath.AxisMax);
        Assert.Equal(AxisCurve.PointCount, CurveMath.PointCount);
    }

    [Fact]
    public void LinearPoints_AreEvenlySpacedAndSamePointsComparesByValue()
    {
        int[] linear = CurveMath.LinearPoints();
        Assert.Equal(0, linear[0]);
        Assert.Equal(CurveMath.AxisMax, linear[^1]);
        Assert.True(CurveMath.SamePoints(linear, CurveMath.LinearPoints()));
        Assert.False(CurveMath.SamePoints(linear, null));
        int[] other = CurveMath.LinearPoints();
        other[3]++;
        Assert.False(CurveMath.SamePoints(linear, other));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.5f)]
    [InlineData(1f)]
    public void LinearShape_IsIdentity(float x) => Assert.Equal(x, CurveMath.CurveShape(x, 0), 3);

    [Fact]
    public void MarkerNormalized_IsNullWithoutSpan()
        => Assert.Null(CurveMath.MarkerNormalized(100, 0, 0, 0));
}

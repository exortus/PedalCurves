using AxisCurves.Core;

namespace AxisCurves.Core.Tests;

public class AxisCalibrationTests
{
    private static AxisCalibration Range(int released, int pressed) =>
        new() { RawReleased = released, RawPressed = pressed };

    [Fact]
    public void Normalize_MapsReleasedAndPressedToZeroAndOne()
    {
        AxisCalibration c = Range(100, 900);

        Assert.Equal(0.0, c.Normalize(100), 6);
        Assert.Equal(0.5, c.Normalize(500), 6);
        Assert.Equal(1.0, c.Normalize(900), 6);
    }

    [Fact]
    public void Normalize_ClampsOutsideTheRange()
    {
        AxisCalibration c = Range(100, 900);

        Assert.Equal(0.0, c.Normalize(-50), 6);
        Assert.Equal(1.0, c.Normalize(5000), 6);
    }

    [Fact]
    public void Normalize_WorksWhenTheSensorCountsDownwards()
    {
        AxisCalibration c = Range(900, 100);

        Assert.Equal(0.0, c.Normalize(900), 6);
        Assert.Equal(0.25, c.Normalize(700), 6);
        Assert.Equal(1.0, c.Normalize(100), 6);
    }

    [Fact]
    public void Normalize_Invert_FlipsTheResult()
    {
        AxisCalibration c = Range(0, 1000) with { Invert = true };

        Assert.Equal(1.0, c.Normalize(0), 6);
        Assert.Equal(0.75, c.Normalize(250), 6);
        Assert.Equal(0.0, c.Normalize(1000), 6);
    }

    [Fact]
    public void Normalize_DeadzonesCutBothEnds()
    {
        AxisCalibration c = Range(0, 1000) with { DeadzoneLowPercent = 10, DeadzoneHighPercent = 20 };

        Assert.Equal(0.0, c.Normalize(50), 6);
        Assert.Equal(0.0, c.Normalize(100), 6);
        Assert.Equal(1.0, c.Normalize(800), 6);
        Assert.Equal(1.0, c.Normalize(950), 6);
        // Middle of the live zone (10%..80%) is 45% of the travel.
        Assert.Equal(0.5, c.Normalize(450), 6);
    }

    [Fact]
    public void Normalize_ZeroSpan_IsZeroAndNotUsable()
    {
        AxisCalibration c = Range(300, 300);

        Assert.False(c.HasUsableRange);
        Assert.Equal(0.0, c.Normalize(300), 6);
        Assert.Equal(0.0, c.Normalize(999), 6);
    }

    [Fact]
    public void Normalize_ExcessiveDeadzones_StillGiveAUsableSlope()
    {
        AxisCalibration c = Range(0, 1000) with { DeadzoneLowPercent = 90, DeadzoneHighPercent = 90 };

        double a = c.Normalize(400);
        double b = c.Normalize(450);
        Assert.InRange(a, 0.0, 1.0);
        Assert.InRange(b, 0.0, 1.0);
        Assert.True(b >= a);
    }

    [Fact]
    public void Sanitized_ClampsDeadzones()
    {
        AxisCalibration c = (Range(0, 1) with { DeadzoneLowPercent = -4, DeadzoneHighPercent = 500 }).Sanitized();

        Assert.Equal(0, c.DeadzoneLowPercent);
        Assert.Equal(AxisCalibration.MaxDeadzonePercent, c.DeadzoneHighPercent);
    }

    [Fact]
    public void Normalize_HandlesFullIntRange_WithoutOverflow()
    {
        AxisCalibration c = Range(int.MinValue, int.MaxValue);

        Assert.Equal(0.5, c.Normalize(0), 3);
        Assert.Equal(1.0, c.Normalize(int.MaxValue), 6);
    }
}

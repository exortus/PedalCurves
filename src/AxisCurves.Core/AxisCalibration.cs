namespace AxisCurves.Core;

/// <summary>
/// Turns a raw device value into a normalized 0..1 pedal position:
/// released/pressed raw values (direction is implied), optional inversion and
/// a dead zone at each end of the travel.
/// </summary>
public sealed record AxisCalibration
{
    public const int MaxDeadzonePercent = 40;

    /// <summary>Raw value with the pedal released.</summary>
    public int RawReleased { get; init; }

    /// <summary>Raw value with the pedal fully pressed.</summary>
    public int RawPressed { get; init; } = ushort.MaxValue;

    public bool Invert { get; init; }

    /// <summary>Travel (percent) at the start that is ignored.</summary>
    public int DeadzoneLowPercent { get; init; }

    /// <summary>Travel (percent) at the end after which the output is already 100%.</summary>
    public int DeadzoneHighPercent { get; init; }

    public bool HasUsableRange => RawReleased != RawPressed;

    /// <summary>Position along the physical travel, 0 = released, 1 = pressed, before inversion and dead zones.</summary>
    public double Travel(int raw)
    {
        long span = (long)RawPressed - RawReleased;
        if (span == 0) return 0.0;
        double t = ((double)raw - RawReleased) / span;
        return Math.Clamp(t, 0.0, 1.0);
    }

    public double Normalize(int raw)
    {
        double x = Travel(raw);
        if (Invert) x = 1.0 - x;
        double low = Math.Clamp(DeadzoneLowPercent, 0, MaxDeadzonePercent) / 100.0;
        double high = 1.0 - Math.Clamp(DeadzoneHighPercent, 0, MaxDeadzonePercent) / 100.0;
        if (high - low < 0.05) high = low + 0.05;
        return Math.Clamp((x - low) / (high - low), 0.0, 1.0);
    }

    public AxisCalibration Sanitized() => this with
    {
        DeadzoneLowPercent = Math.Clamp(DeadzoneLowPercent, 0, MaxDeadzonePercent),
        DeadzoneHighPercent = Math.Clamp(DeadzoneHighPercent, 0, MaxDeadzonePercent),
    };
}

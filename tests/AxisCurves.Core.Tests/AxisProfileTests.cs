using AxisCurves.Core;

namespace AxisCurves.Core.Tests;

public class AxisProfileTests
{
    private static string TempFile() =>
        Path.Combine(Path.GetTempPath(), "axis-curves-tests-" + Guid.NewGuid().ToString("N"), "profile.json");

    private static AxisDeviceInfo Device(string? serial = "S1") => new(
        "path", 0x1209, 0xABCD, "Brake Pedal", serial,
        [new AxisDescriptor(1, 0x30, "X", 0, 1023), new AxisDescriptor(1, 0x31, "Y", 0, 1023)]);

    [Fact]
    public void Default_HasBrakeAndThrottleOnDifferentOutputs()
    {
        AxisProfile p = AxisProfile.CreateDefault();

        Assert.Equal(2, p.Channels.Count);
        Assert.NotNull(p.Channel(AxisProfile.BrakeId));
        Assert.NotNull(p.Channel(AxisProfile.ThrottleId));
        Assert.NotEqual(p.Channel("brake")!.OutputAxis, p.Channel("throttle")!.OutputAxis);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsEverything()
    {
        string path = TempFile();
        AxisDeviceInfo dev = Device();
        AxisProfile profile = AxisProfile.CreateDefault() with
        {
            VJoyDeviceId = 3,
            AutoStart = true,
            UserCurves = [new NamedCurve("Wet", AxisCurve.FromGamma(1.8))],
            Channels =
            [
                new AxisChannelProfile
                {
                    Id = "brake",
                    Source = AxisSourceRef.From(dev, dev.Axes[1]),
                    Calibration = new AxisCalibration { RawReleased = 12, RawPressed = 900, Invert = true, DeadzoneLowPercent = 3 },
                    CurvePoints = AxisCurve.FromGamma(2.0),
                    OutputAxis = VJoyAxis.Rz,
                },
                new AxisChannelProfile { Id = "throttle", Enabled = false },
            ],
        };

        Assert.True(AxisProfileStore.Save(profile, path));
        AxisProfile loaded = AxisProfileStore.Load(path);

        Assert.Equal(3, loaded.VJoyDeviceId);
        Assert.True(loaded.AutoStart);
        AxisChannelProfile brake = loaded.Channel("brake")!;
        Assert.Equal(VJoyAxis.Rz, brake.OutputAxis);
        Assert.Equal(900, brake.Calibration.RawPressed);
        Assert.True(brake.Calibration.Invert);
        Assert.Equal(0x31, brake.Source!.Usage);
        Assert.Equal("S1", brake.Source.SerialNumber);
        Assert.True(AxisCurve.SamePoints(AxisCurve.FromGamma(2.0), brake.CurvePoints));
        Assert.False(loaded.Channel("throttle")!.Enabled);
        Assert.Equal("Wet", loaded.UserCurves.Single().Name);
    }

    [Fact]
    public void Load_MissingFile_GivesDefaults()
    {
        AxisProfile p = AxisProfileStore.Load(TempFile());

        Assert.Equal(2, p.Channels.Count);
    }

    [Fact]
    public void Load_DamagedFile_GivesDefaultsAndKeepsACopy()
    {
        string path = TempFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ this is not json");

        AxisProfile p = AxisProfileStore.Load(path);

        Assert.Equal(2, p.Channels.Count);
        Assert.True(File.Exists(path + ".damaged"));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Sanitized_RepairsBadValuesAndAddsMissingChannels()
    {
        var bad = new AxisProfile
        {
            VJoyDeviceId = 99,
            Channels =
            [
                new AxisChannelProfile
                {
                    Id = "brake",
                    CurvePoints = [1, 2],
                    OutputAxis = (VJoyAxis)999,
                    Calibration = new AxisCalibration { DeadzoneLowPercent = 80 },
                },
                new AxisChannelProfile { Id = "brake" },
                new AxisChannelProfile { Id = " " },
            ],
            UserCurves =
            [
                new NamedCurve("ok", AxisCurve.LinearPoints()),
                new NamedCurve("OK", AxisCurve.LinearPoints()),
                new NamedCurve("short", [1, 2, 3]),
            ],
        };

        AxisProfile fixedProfile = bad.Sanitized();

        Assert.Equal(16, fixedProfile.VJoyDeviceId);
        Assert.Equal(2, fixedProfile.Channels.Count);
        Assert.NotNull(fixedProfile.Channel("throttle"));
        AxisChannelProfile brake = fixedProfile.Channel("brake")!;
        Assert.True(AxisCurve.IsValid(brake.CurvePoints));
        Assert.Equal(VJoyAxis.X, brake.OutputAxis);
        Assert.Equal(AxisCalibration.MaxDeadzonePercent, brake.Calibration.DeadzoneLowPercent);
        Assert.Single(fixedProfile.UserCurves);
    }

    [Fact]
    public void SourceRef_MatchesByVendorProductAndSerial()
    {
        AxisDeviceInfo dev = Device("S1");
        AxisSourceRef source = AxisSourceRef.From(dev, dev.Axes[0]);

        Assert.True(source.MatchesDevice(dev));
        Assert.False(source.MatchesDevice(Device("S2")));
        Assert.False(source.MatchesDevice(dev with { ProductId = 1 }));
        // A device without a serial number matches on ids alone.
        Assert.True(source.MatchesDevice(Device(null)));
        Assert.True((source with { SerialNumber = null }).MatchesDevice(Device("S9")));
    }

    [Fact]
    public void SourceRef_FindsItsAxisByUsage()
    {
        AxisDeviceInfo dev = Device();
        AxisSourceRef source = AxisSourceRef.From(dev, dev.Axes[1]);

        Assert.Equal(1, source.IndexIn(dev));
        Assert.Equal(-1, (source with { Usage = 0x35 }).IndexIn(dev));
    }
}

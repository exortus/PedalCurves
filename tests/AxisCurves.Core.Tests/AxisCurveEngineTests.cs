using AxisCurves.Core;

namespace AxisCurves.Core.Tests;

public class AxisCurveEngineTests
{
    private static AxisDeviceInfo Pedals(string id = "dev1", int pid = 0x0001) => new(
        id, 0x2341, pid, "Arduino pedals", id,
        [
            new AxisDescriptor(1, 0x30, "X", 0, 1000),
            new AxisDescriptor(1, 0x31, "Y", 0, 1000),
        ]);

    private static AxisChannelProfile Channel(string id, AxisDeviceInfo dev, int axisIndex, VJoyAxis output, int[]? curve = null) => new()
    {
        Id = id,
        Source = AxisSourceRef.From(dev, dev.Axes[axisIndex]),
        Calibration = new AxisCalibration { RawReleased = 0, RawPressed = 1000 },
        CurvePoints = curve ?? AxisCurve.LinearPoints(),
        OutputAxis = output,
    };

    private static AxisProfile Profile(params AxisChannelProfile[] channels) =>
        AxisProfile.CreateDefault() with { Channels = channels.ToList() };

    private static AxisCurveEngine NewEngine(FakeProvider provider, FakeJoystick joystick) =>
        new(provider, joystick) { RetryDelayMs = 40 };

    [Fact]
    public void LinearCurve_PassesThePositionToVJoy()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        AxisDeviceInfo dev = Pedals();
        provider.Plug(dev);
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        engine.Apply(Profile(Channel("throttle", dev, 0, VJoyAxis.X)));
        engine.Start();
        Assert.Equal(VirtualJoystickState.Ok, engine.EnableOutput());
        Assert.True(Wait.Until(() => provider.Current("dev1") is not null));

        provider.Current("dev1")!.Push(500, 0);

        Assert.True(Wait.Until(() => joystick.Get(VJoyAxis.X) is not null));
        Assert.InRange(joystick.Get(VJoyAxis.X)!.Value, 16383, 16384);
        ChannelReading reading = engine.GetReading("throttle");
        Assert.Equal(ChannelStatus.Active, reading.Status);
        Assert.Equal(500, reading.Raw);
        Assert.InRange(reading.Input, 32767, 32768);
    }

    [Fact]
    public void Curve_ShapesTheOutput()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        AxisDeviceInfo dev = Pedals();
        provider.Plug(dev);
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        engine.Apply(Profile(Channel("brake", dev, 1, VJoyAxis.Y, AxisCurve.FromGamma(2.0))));
        engine.Start();
        engine.EnableOutput();
        Assert.True(Wait.Until(() => provider.Current("dev1") is not null));

        provider.Current("dev1")!.Push(0, 500);

        // Half travel with gamma 2 is a quarter of the output.
        Assert.True(Wait.Until(() => joystick.Get(VJoyAxis.Y) is not null));
        Assert.InRange(joystick.Get(VJoyAxis.Y)!.Value, 8191, 8192);
    }

    [Fact]
    public void WithoutOutput_NothingIsSentButReadingsStillUpdate()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        AxisDeviceInfo dev = Pedals();
        provider.Plug(dev);
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        engine.Apply(Profile(Channel("throttle", dev, 0, VJoyAxis.X)));
        engine.Start();
        Assert.True(Wait.Until(() => provider.Current("dev1") is not null));

        provider.Current("dev1")!.Push(1000, 0);

        Assert.True(Wait.Until(() => engine.GetReading("throttle").Raw == 1000));
        Assert.Equal(0, joystick.SetCount);
        Assert.Equal(AxisCurve.AxisMax, engine.GetReading("throttle").Curve);
    }

    [Fact]
    public void ChangingTheCurve_UpdatesOutputEvenWhilePedalIsIdle()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        AxisDeviceInfo dev = Pedals();
        provider.Plug(dev);
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        AxisProfile linear = Profile(Channel("throttle", dev, 0, VJoyAxis.X));
        engine.Apply(linear);
        engine.Start();
        engine.EnableOutput();
        Assert.True(Wait.Until(() => provider.Current("dev1") is not null));
        provider.Current("dev1")!.Push(500, 0);
        Assert.True(Wait.Until(() => joystick.Get(VJoyAxis.X) is >= 16383));

        engine.Apply(Profile(linear.Channels[0] with { CurvePoints = AxisCurve.FromGamma(2.0) }));

        Assert.True(Wait.Until(() => joystick.Get(VJoyAxis.X) is >= 8191 and <= 8192));
        Assert.Equal(1, provider.OpenCount);
    }

    [Fact]
    public void TwoChannelsOnOneDevice_ShareOneConnection()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        AxisDeviceInfo dev = Pedals();
        provider.Plug(dev);
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        engine.Apply(Profile(
            Channel("throttle", dev, 0, VJoyAxis.X),
            Channel("brake", dev, 1, VJoyAxis.Y)));
        engine.Start();
        engine.EnableOutput();
        Assert.True(Wait.Until(() => provider.Current("dev1") is not null));

        provider.Current("dev1")!.Push(1000, 250);

        Assert.True(Wait.Until(() => joystick.Get(VJoyAxis.X) == 32767 && joystick.Get(VJoyAxis.Y) is >= 8191 and <= 8192));
        Assert.Equal(1, provider.OpenCount);
    }

    [Fact]
    public void TwoDevices_AreReadIndependently()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        AxisDeviceInfo a = Pedals("devA", 1);
        AxisDeviceInfo b = Pedals("devB", 2);
        provider.Plug(a);
        provider.Plug(b);
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        engine.Apply(Profile(
            Channel("throttle", a, 0, VJoyAxis.X),
            Channel("brake", b, 0, VJoyAxis.Y)));
        engine.Start();
        engine.EnableOutput();
        Assert.True(Wait.Until(() => provider.Current("devA") is not null && provider.Current("devB") is not null));

        provider.Current("devA")!.Push(1000, 0);
        provider.Current("devB")!.Push(0, 0);

        Assert.True(Wait.Until(() => joystick.Get(VJoyAxis.X) == 32767 && joystick.Get(VJoyAxis.Y) == 0));
    }

    [Fact]
    public void UnpluggedPedal_IsReleasedInTheGame_AndRecoversWhenReconnected()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        AxisDeviceInfo dev = Pedals();
        provider.Plug(dev);
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        engine.Apply(Profile(Channel("brake", dev, 0, VJoyAxis.Y)));
        engine.Start();
        engine.EnableOutput();
        Assert.True(Wait.Until(() => provider.Current("dev1") is not null));
        FakeDevice first = provider.Current("dev1")!;
        first.Push(1000, 0);
        Assert.True(Wait.Until(() => joystick.Get(VJoyAxis.Y) == 32767));

        provider.Unplug("dev1");
        first.Unplug();

        Assert.True(Wait.Until(() => engine.GetReading("brake").Status == ChannelStatus.DeviceMissing));
        Assert.True(Wait.Until(() => joystick.Get(VJoyAxis.Y) == 0));

        provider.Plug(dev);
        Assert.True(Wait.Until(() => provider.OpenCount == 2));
        provider.Current("dev1")!.Push(400, 0);
        Assert.True(Wait.Until(() => engine.GetReading("brake").Status == ChannelStatus.Active && joystick.Get(VJoyAxis.Y) is >= 13106 and <= 13108));
    }

    [Fact]
    public void ChannelWithoutSource_ReportsNoSource_AndDisabledChannelIsIgnored()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        engine.Apply(Profile(
            new AxisChannelProfile { Id = "brake" },
            new AxisChannelProfile { Id = "throttle", Enabled = false }));

        engine.Start();

        Assert.Equal(ChannelStatus.NoSource, engine.GetReading("brake").Status);
        Assert.Equal(ChannelStatus.Disabled, engine.GetReading("throttle").Status);
        Assert.Equal(0, provider.OpenCount);
    }

    [Fact]
    public void MissingDevice_IsReportedAndLaterFound()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        AxisDeviceInfo dev = Pedals();
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        engine.Apply(Profile(Channel("throttle", dev, 0, VJoyAxis.X)));
        engine.Start();

        Assert.True(Wait.Until(() => engine.GetReading("throttle").Status == ChannelStatus.DeviceMissing));

        provider.Plug(dev);
        Assert.True(Wait.Until(() => engine.GetReading("throttle").Status == ChannelStatus.Active));
    }

    [Fact]
    public void AxisMissingOnDevice_IsReported()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        AxisDeviceInfo dev = Pedals();
        provider.Plug(dev);
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        AxisChannelProfile wrongAxis = Channel("throttle", dev, 0, VJoyAxis.X);
        engine.Apply(Profile(wrongAxis with { Source = wrongAxis.Source! with { Usage = 0x35 } }));

        engine.Start();

        Assert.True(Wait.Until(() => engine.GetReading("throttle").Status == ChannelStatus.AxisMissing));
    }

    [Fact]
    public void EnableOutput_WhenDriverMissing_ReturnsTheReasonAndStaysOff()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick { AcquireResult = VirtualJoystickState.DriverNotInstalled };
        using AxisCurveEngine engine = NewEngine(provider, joystick);

        Assert.Equal(VirtualJoystickState.DriverNotInstalled, engine.EnableOutput());
        Assert.False(engine.IsOutputOn);
    }

    [Fact]
    public void DisableOutput_ZeroesTheAxesAndReleasesTheDevice()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        AxisDeviceInfo dev = Pedals();
        provider.Plug(dev);
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        engine.Apply(Profile(Channel("throttle", dev, 0, VJoyAxis.X)));
        engine.Start();
        engine.EnableOutput();
        Assert.True(Wait.Until(() => provider.Current("dev1") is not null));
        provider.Current("dev1")!.Push(1000, 0);
        Assert.True(Wait.Until(() => joystick.Get(VJoyAxis.X) == 32767));

        engine.DisableOutput();

        Assert.Equal(0, joystick.Get(VJoyAxis.X));
        Assert.False(joystick.Acquired);
        Assert.False(engine.IsOutputOn);
    }

    [Fact]
    public void Apply_UsesTheConfiguredVJoyDevice()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        engine.Apply(AxisProfile.CreateDefault() with { VJoyDeviceId = 4 });

        engine.EnableOutput();

        Assert.Equal(4, joystick.AcquiredDevice);
    }

    [Fact]
    public void Stop_EndsTheReaderThreadsAndClosesTheDevice()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        AxisDeviceInfo dev = Pedals();
        provider.Plug(dev);
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        engine.Apply(Profile(Channel("throttle", dev, 0, VJoyAxis.X)));
        engine.Start();
        Assert.True(Wait.Until(() => provider.Current("dev1") is not null));
        FakeDevice device = provider.Current("dev1")!;

        engine.Stop();

        Assert.True(device.Disposed);
        Assert.False(engine.IsRunning);
        Assert.Equal(ChannelStatus.Stopped, engine.GetReading("throttle").Status);
    }

    [Fact]
    public void ChangingTheSource_ReopensTheNewDevice()
    {
        var provider = new FakeProvider();
        var joystick = new FakeJoystick();
        AxisDeviceInfo a = Pedals("devA", 1);
        AxisDeviceInfo b = Pedals("devB", 2);
        provider.Plug(a);
        provider.Plug(b);
        using AxisCurveEngine engine = NewEngine(provider, joystick);
        engine.Apply(Profile(Channel("throttle", a, 0, VJoyAxis.X)));
        engine.Start();
        Assert.True(Wait.Until(() => provider.Current("devA") is not null));

        engine.Apply(Profile(Channel("throttle", b, 0, VJoyAxis.X)));

        Assert.True(Wait.Until(() => provider.Current("devB") is not null));
        Assert.True(provider.Current("devA")!.Disposed);
    }
}

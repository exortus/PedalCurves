using System.IO;
using AxisCurves.Core;
using PedalCurves.App.Localization;
using PedalCurves.App.ViewModels;

namespace PedalCurves.App.Tests;

public sealed class AxisCurvesViewModelTests
{
    private static readonly AxisDeviceInfo Pedals = new(
        "path-1", 0x2341, 0x8036, "Load cell pedal", "SN1",
        [new AxisDescriptor(1, 0x30, "X", 0, 1023), new AxisDescriptor(1, 0x31, "Y", 0, 1023)]);

    private sealed class Rig : IDisposable
    {
        public Rig(AxisProfile? profile = null)
        {
            Directory = Path.Combine(Path.GetTempPath(), "axis-vm-tests-" + Guid.NewGuid().ToString("N"));
            ProfilePath = Path.Combine(Directory, "profile.json");
            if (profile is not null) AxisProfileStore.Save(profile, ProfilePath);
            Provider = new StubProvider(Pedals);
            Joystick = new StubJoystick();
            Vm = new AxisCurvesViewModel(
                new LocalizationService("en"),
                () => Engine = new AxisCurveEngine(Provider, Joystick),
                ProfilePath);
        }

        public string Directory { get; }

        public string ProfilePath { get; }

        public StubProvider Provider { get; }

        public StubJoystick Joystick { get; }

        public AxisCurvesViewModel Vm { get; }

        public AxisCurveEngine? Engine { get; private set; }

        public void Dispose()
        {
            Vm.Dispose();
            try { System.IO.Directory.Delete(Directory, recursive: true); } catch (IOException) { }
        }
    }

    private sealed class StubProvider(params AxisDeviceInfo[] devices) : IAxisDeviceProvider
    {
        public IReadOnlyList<AxisDeviceInfo> Enumerate() => devices;

        // The view model tests never need real reports: the reader thread just keeps waiting.
        public IAxisInputDevice Open(AxisDeviceInfo device) => new IdleDevice(device);
    }

    private sealed class IdleDevice(AxisDeviceInfo info) : IAxisInputDevice
    {
        public AxisDeviceInfo Info { get; } = info;

        public bool TryRead(Span<int> values, int timeoutMs)
        {
            Thread.Sleep(Math.Min(timeoutMs, 20));
            return false;
        }

        public void Dispose()
        {
        }
    }

    private sealed class StubJoystick : IVirtualJoystick
    {
        public VirtualJoystickState AcquireResult { get; set; } = VirtualJoystickState.Ok;

        public bool Acquired { get; private set; }

        public bool IsDriverAvailable() => AcquireResult != VirtualJoystickState.DriverNotInstalled;

        public VirtualJoystickState Acquire(int deviceId)
        {
            if (AcquireResult != VirtualJoystickState.Ok) return AcquireResult;
            Acquired = true;
            return VirtualJoystickState.Ok;
        }

        public bool HasAxis(VJoyAxis axis) => true;

        public void SetAxis(VJoyAxis axis, int value)
        {
        }

        public void Release() => Acquired = false;

        public void Dispose()
        {
        }
    }

    private static AxisProfile ProfileWithBrakeOnPedals(int[]? curve = null, bool autoStart = false) =>
        AxisProfile.CreateDefault() with
        {
            AutoStart = autoStart,
            VJoyDeviceId = 2,
            Channels =
            [
                new AxisChannelProfile
                {
                    Id = AxisProfile.BrakeId,
                    Source = AxisSourceRef.From(Pedals, Pedals.Axes[1]),
                    CurvePoints = curve ?? AxisCurve.FromGamma(2.0),
                    OutputAxis = VJoyAxis.Y,
                },
                new AxisChannelProfile { Id = AxisProfile.ThrottleId, OutputAxis = VJoyAxis.X },
            ],
        };

    [Fact]
    public void WithoutAnEngine_NothingHappens()
    {
        var vm = new AxisCurvesViewModel(new LocalizationService("en"));

        Assert.False(vm.IsAvailable);
        vm.StartupAutoStart();
        vm.Activate();
        vm.Deactivate();
        vm.Dispose();
    }

    [Fact]
    public async Task SavedProfile_IsShownOnTheChannelsAfterDevicesAreListed()
    {
        using var rig = new Rig(ProfileWithBrakeOnPedals());

        rig.Vm.StartupAutoStart();
        await rig.Vm.RefreshDevicesCommand.ExecuteAsync(null);

        Assert.Equal(1, rig.Vm.SelectedVJoyIndex);
        Assert.True(AxisCurve.SamePoints(AxisCurve.FromGamma(2.0), rig.Vm.Brake.CurvePoints));
        Assert.Equal(1, rig.Vm.Brake.SelectedDeviceIndex);
        Assert.Equal(1, rig.Vm.Brake.SelectedAxisIndex);
        Assert.Contains("Load cell pedal", rig.Vm.Brake.DeviceNames[1]);
        Assert.Equal(0, rig.Vm.Throttle.SelectedDeviceIndex);
        Assert.False(rig.Vm.Throttle.HasSource);
    }

    [Fact]
    public void EditingTheCurve_ReachesTheEngineAndIsSavedOnDispose()
    {
        var rig = new Rig(ProfileWithBrakeOnPedals(AxisCurve.LinearPoints()));
        try
        {
            rig.Vm.StartupAutoStart();

            Assert.True(rig.Vm.Brake.TryCommitCurvePoint(4, 1000));

            Assert.Equal(1000, rig.Engine!.Profile.Channel(AxisProfile.BrakeId)!.CurvePoints[4]);
        }
        finally
        {
            rig.Vm.Dispose();
        }

        Assert.Equal(1000, AxisProfileStore.Load(rig.ProfilePath).Channel(AxisProfile.BrakeId)!.CurvePoints[4]);
        Directory.Delete(rig.Directory, recursive: true);
    }

    [Fact]
    public void CommitPoint_RejectsBadIndexAndClampsValue()
    {
        using var rig = new Rig();
        rig.Vm.StartupAutoStart();

        Assert.False(rig.Vm.Throttle.TryCommitCurvePoint(-1, 10));
        Assert.False(rig.Vm.Throttle.TryCommitCurvePoint(9, 10));
        Assert.True(rig.Vm.Throttle.TryCommitCurvePoint(2, 999999));
        Assert.Equal(AxisCurve.AxisMax, rig.Vm.Throttle.CurvePoints[2]);
    }

    [Fact]
    public void AutoStart_TurnsTheOutputOnWithoutOpeningThePage()
    {
        using var rig = new Rig(ProfileWithBrakeOnPedals(autoStart: true));

        rig.Vm.StartupAutoStart();

        Assert.True(rig.Vm.IsOutputOn);
        Assert.True(rig.Joystick.Acquired);
        Assert.Equal("ok", rig.Vm.OutputStatusKind);
    }

    [Fact]
    public void WithoutAutoStart_OutputStaysOffUntilToggled()
    {
        using var rig = new Rig(ProfileWithBrakeOnPedals(autoStart: false));
        rig.Vm.StartupAutoStart();
        Assert.False(rig.Vm.IsOutputOn);

        rig.Vm.ToggleOutputCommand.Execute(null);
        Assert.True(rig.Vm.IsOutputOn);

        rig.Vm.ToggleOutputCommand.Execute(null);
        Assert.False(rig.Vm.IsOutputOn);
        Assert.False(rig.Joystick.Acquired);
    }

    [Fact]
    public void MissingDriver_IsExplainedAndOutputStaysOff()
    {
        using var rig = new Rig();
        rig.Joystick.AcquireResult = VirtualJoystickState.DriverNotInstalled;
        rig.Vm.StartupAutoStart();

        rig.Vm.ToggleOutputCommand.Execute(null);

        Assert.False(rig.Vm.IsOutputOn);
        Assert.Equal("danger", rig.Vm.OutputStatusKind);
        Assert.Contains("vJoy", rig.Vm.OutputStatusText);
    }

    [Fact]
    public void SavedCurves_AreSharedByBothPedalsAndCanBeDeleted()
    {
        using var rig = new Rig();
        rig.Vm.PromptNameOverride = _ => "Wet";
        rig.Vm.StartupAutoStart();
        rig.Vm.Brake.TryCommitCurvePoint(4, 5000);

        rig.Vm.Brake.SavePresetCommand.Execute(null);

        Assert.Single(rig.Vm.UserCurves);
        Assert.Equal("Wet", rig.Vm.UserCurves[0].Name);
        Assert.Contains("Wet", rig.Vm.Throttle.PresetItems);
        Assert.Equal(1, rig.Vm.Brake.SelectedPresetIndex);

        rig.Vm.Throttle.SelectedPresetIndex = 1;
        Assert.Equal(5000, rig.Vm.Throttle.CurvePoints[4]);

        rig.Vm.Throttle.DeletePresetCommand.Execute(null);
        Assert.Empty(rig.Vm.UserCurves);
        Assert.Equal(0, rig.Vm.Throttle.SelectedPresetIndex);
    }

    [Fact]
    public void CancelledNamePrompt_SavesNothing()
    {
        using var rig = new Rig();
        rig.Vm.PromptNameOverride = _ => null;
        rig.Vm.StartupAutoStart();

        rig.Vm.Throttle.SavePresetCommand.Execute(null);

        Assert.Empty(rig.Vm.UserCurves);
    }

    [Fact]
    public void BuiltInTile_ReplacesTheCurve()
    {
        using var rig = new Rig();
        rig.Vm.StartupAutoStart();

        rig.Vm.Throttle.ApplyTileCommand.Execute("progressive");

        Assert.True(AxisCurve.SamePoints(AxisCurvePresets.PointsFor("progressive"), rig.Vm.Throttle.CurvePoints));

        rig.Vm.Throttle.ResetCurveCommand.Execute(null);
        Assert.True(AxisCurve.SamePoints(AxisCurve.LinearPoints(), rig.Vm.Throttle.CurvePoints));
    }

    [Fact]
    public async Task ChoosingADevice_SelectsItsFirstAxisAndStartsFromItsFullRange()
    {
        using var rig = new Rig();
        rig.Vm.StartupAutoStart();
        await rig.Vm.RefreshDevicesCommand.ExecuteAsync(null);

        rig.Vm.Throttle.SelectedDeviceIndex = 1;

        Assert.True(rig.Vm.Throttle.HasSource);
        Assert.Equal(0, rig.Vm.Throttle.SelectedAxisIndex);
        Assert.Equal(["X", "Y"], rig.Vm.Throttle.AxisNames.ToArray());
        Assert.Equal(0, rig.Vm.Throttle.RawReleased);
        Assert.Equal(1023, rig.Vm.Throttle.RawPressed);
        Assert.Equal(0x30, rig.Engine!.Profile.Channel(AxisProfile.ThrottleId)!.Source!.Usage);
    }

    [Fact]
    public void CurveNameRules()
    {
        Assert.True(AxisCurvesViewModel.IsValidCurveName("Wet"));
        Assert.False(AxisCurvesViewModel.IsValidCurveName("   "));
        Assert.False(AxisCurvesViewModel.IsValidCurveName(null));
        Assert.False(AxisCurvesViewModel.IsValidCurveName(new string('x', 41)));
    }
}

using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using AxisCurves.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PedalCurves.App.Localization;
using PedalCurves.App.Views;

namespace PedalCurves.App.ViewModels;

/// <summary>
/// Axis-curves page: reads pedals from any game controller, shapes them with a curve and sends them to a
/// vJoy virtual joystick. Construction does no I/O; the profile is loaded and the devices are opened the
/// first time the page is shown (or at start-up when "start automatically" is on).
/// </summary>
public sealed partial class AxisCurvesViewModel : ObservableObject, IDisposable
{
    private const string BrakeTitleKey = "AxisCurves_Brake";
    private const string ThrottleTitleKey = "AxisCurves_Throttle";
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(33);
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(600);
    private const int DeviceRefreshEveryTicks = 90; // about every 3 seconds while the page is visible

    private readonly LocalizationService _loc;
    private readonly Func<AxisCurveEngine>? _engineFactory;
    private readonly string _profilePath;

    private AxisCurveEngine? _engine;
    private AxisProfile _profile = AxisProfile.CreateDefault();
    private List<NamedCurve> _userCurves = [];
    private IReadOnlyList<AxisDeviceInfo> _devices = [];
    private DispatcherTimer? _pollTimer;
    private DispatcherTimer? _saveTimer;
    private int _tick;
    private bool _refreshingDevices;
    private bool _loadingProfile;
    private bool _driverMissing;
    private VirtualJoystickState _lastOutputResult = VirtualJoystickState.Ok;
    private int _selectedVJoyIndex;
    private bool _autoStart;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutputButtonText))]
    private bool _isOutputOn;
    [ObservableProperty] private string _outputStatusText = string.Empty;
    [ObservableProperty] private string _outputStatusKind = "muted";

    public AxisCurvesViewModel(
        LocalizationService localization,
        Func<AxisCurveEngine>? engineFactory = null,
        string? profilePath = null)
    {
        _loc = localization;
        _engineFactory = engineFactory;
        _profilePath = profilePath ?? AxisProfileStore.DefaultPath;
        Brake = new AxisChannelViewModel(AxisProfile.BrakeId, BrakeTitleKey, localization, this);
        Throttle = new AxisChannelViewModel(AxisProfile.ThrottleId, ThrottleTitleKey, localization, this);
        Brake.Changed += OnChannelChanged;
        Throttle.Changed += OnChannelChanged;
        VJoyDeviceNames = Enumerable.Range(1, 16).Select(n => n.ToString(CultureInfo.InvariantCulture)).ToArray();
        UpdateOutputStatus();
        localization.PropertyChanged += (_, _) =>
        {
            Brake.RefreshLocalizedText();
            Throttle.RefreshLocalizedText();
            UpdateOutputStatus();
            OnPropertyChanged(nameof(OutputButtonText));
        };
    }

    public LocalizationService Loc => _loc;

    public string OutputButtonText => _loc[IsOutputOn ? "AxisCurves_StopOutput" : "AxisCurves_StartOutput"];

    public AxisChannelViewModel Brake { get; }

    public AxisChannelViewModel Throttle { get; }

    /// <summary>False when no engine was supplied (for example the no-autoconnect smoke mode).</summary>
    public bool IsAvailable => _engineFactory is not null;

    public string[] VJoyDeviceNames { get; }

    internal IReadOnlyList<NamedCurve> UserCurves => _userCurves;

    internal Func<string, string?>? PromptNameOverride { get; set; }

    public int SelectedVJoyIndex
    {
        get => _selectedVJoyIndex;
        set
        {
            if (_loadingProfile || value < 0 || value > 15) return;
            if (!SetProperty(ref _selectedVJoyIndex, value)) return;
            bool wasOn = IsOutputOn;
            if (wasOn) StopOutput();
            OnChannelChanged(this, EventArgs.Empty);
            if (wasOn) StartOutput();
        }
    }

    public bool AutoStart
    {
        get => _autoStart;
        set
        {
            if (!SetProperty(ref _autoStart, value)) return;
            if (!_loadingProfile) OnChannelChanged(this, EventArgs.Empty);
        }
    }

    // ---- lifecycle ----

    /// <summary>Call once at start-up: when the profile says so, output starts without opening the page.</summary>
    public void StartupAutoStart()
    {
        if (!EnsureInitialized()) return;
        if (_profile.AutoStart) StartOutput();
    }

    /// <summary>The page became visible.</summary>
    public void Activate()
    {
        if (!EnsureInitialized()) return;
        _driverMissing = _engine is not null && !_engine.IsVirtualJoystickAvailable();
        UpdateOutputStatus();
        PollOnce();
        _ = RefreshDevicesAsync();
        _tick = 0;
        _pollTimer ??= CreatePollTimer();
        _pollTimer.Start();
    }

    /// <summary>The page was hidden. Output keeps running; only the live display stops.</summary>
    public void Deactivate()
    {
        _pollTimer?.Stop();
        FlushSave();
    }

    public void Dispose()
    {
        _pollTimer?.Stop();
        FlushSave();
        _engine?.Dispose();
        _engine = null;
    }

    private DispatcherTimer CreatePollTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = PollInterval };
        timer.Tick += (_, _) =>
        {
            PollOnce();
            if (++_tick % DeviceRefreshEveryTicks == 0) _ = RefreshDevicesAsync();
        };
        return timer;
    }

    private bool EnsureInitialized()
    {
        if (_engine is not null) return true;
        if (_engineFactory is null) return false;

        _profile = AxisProfileStore.Load(_profilePath);
        _userCurves = _profile.UserCurves.Select(c => new NamedCurve(c.Name, (int[])c.Points.Clone())).ToList();
        _engine = _engineFactory();
        _engine.Apply(_profile);
        _engine.Start();
        ShowProfile();
        return true;
    }

    private void ShowProfile()
    {
        _loadingProfile = true;
        try
        {
            SetProperty(ref _selectedVJoyIndex, Math.Clamp(_profile.VJoyDeviceId, 1, 16) - 1, nameof(SelectedVJoyIndex));
            SetProperty(ref _autoStart, _profile.AutoStart, nameof(AutoStart));
            Brake.Load(_profile.Channel(AxisProfile.BrakeId) ?? new AxisChannelProfile { Id = AxisProfile.BrakeId }, _devices);
            Throttle.Load(_profile.Channel(AxisProfile.ThrottleId) ?? new AxisChannelProfile { Id = AxisProfile.ThrottleId }, _devices);
            Brake.RefreshPresets();
            Throttle.RefreshPresets();
        }
        finally
        {
            _loadingProfile = false;
        }
    }

    // ---- devices ----

    [RelayCommand]
    private async Task RefreshDevicesAsync()
    {
        AxisCurveEngine? engine = _engine;
        if (engine is null || _refreshingDevices) return;
        _refreshingDevices = true;
        try
        {
            IReadOnlyList<AxisDeviceInfo> found = await Task.Run(engine.ListDevices);
            if (_engine is null) return;
            if (!SameDevices(_devices, found))
            {
                _devices = found;
                Brake.SetDevices(found);
                Throttle.SetDevices(found);
            }
        }
        catch (Exception)
        {
            // Enumeration problems just leave the previous list in place.
        }
        finally
        {
            _refreshingDevices = false;
        }
    }

    private static bool SameDevices(IReadOnlyList<AxisDeviceInfo> a, IReadOnlyList<AxisDeviceInfo> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i].Id != b[i].Id || a[i].Axes.Count != b[i].Axes.Count) return false;
        return true;
    }

    // ---- output ----

    [RelayCommand]
    private void ToggleOutput()
    {
        if (!EnsureInitialized()) return;
        if (IsOutputOn) StopOutput();
        else StartOutput();
    }

    private void StartOutput()
    {
        if (_engine is null) return;
        _lastOutputResult = _engine.EnableOutput();
        IsOutputOn = _engine.IsOutputOn;
        _driverMissing = _lastOutputResult == VirtualJoystickState.DriverNotInstalled;
        UpdateOutputStatus();
    }

    private void StopOutput()
    {
        _engine?.DisableOutput();
        IsOutputOn = false;
        _lastOutputResult = VirtualJoystickState.Ok;
        UpdateOutputStatus();
    }

    private void UpdateOutputStatus()
    {
        int id = _selectedVJoyIndex + 1;
        if (IsOutputOn)
        {
            OutputStatusText = Format("AxisCurves_Output_On", id);
            OutputStatusKind = "ok";
            return;
        }

        (string key, string kind) = (_driverMissing, _lastOutputResult) switch
        {
            (true, _) => ("AxisCurves_Output_DriverMissing", "danger"),
            (_, VirtualJoystickState.DeviceNotConfigured) => ("AxisCurves_Output_NotConfigured", "danger"),
            (_, VirtualJoystickState.DeviceBusy) => ("AxisCurves_Output_Busy", "danger"),
            (_, VirtualJoystickState.Failed) => ("AxisCurves_Output_Failed", "danger"),
            _ => ("AxisCurves_Output_Off", "muted"),
        };
        OutputStatusText = Format(key, id);
        OutputStatusKind = kind;
    }

    // ---- profile changes ----

    private void OnChannelChanged(object? sender, EventArgs e)
    {
        if (_loadingProfile || _engine is null) return;
        _profile = BuildProfile();
        _engine.Apply(_profile);
        ScheduleSave();
    }

    private AxisProfile BuildProfile() => _profile with
    {
        VJoyDeviceId = _selectedVJoyIndex + 1,
        AutoStart = _autoStart,
        Channels = [Brake.ToProfile(), Throttle.ToProfile()],
        UserCurves = _userCurves.Select(c => new NamedCurve(c.Name, (int[])c.Points.Clone())).ToList(),
    };

    private void ScheduleSave()
    {
        _saveTimer ??= CreateSaveTimer();
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private DispatcherTimer CreateSaveTimer()
    {
        var timer = new DispatcherTimer { Interval = SaveDelay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            AxisProfileStore.Save(_profile, _profilePath);
        };
        return timer;
    }

    private void FlushSave()
    {
        if (_saveTimer is { IsEnabled: true })
        {
            _saveTimer.Stop();
            AxisProfileStore.Save(_profile, _profilePath);
        }
    }

    private void PollOnce()
    {
        if (_engine is null) return;
        Brake.UpdateLive(_engine.GetReading(AxisProfile.BrakeId));
        Throttle.UpdateLive(_engine.GetReading(AxisProfile.ThrottleId));
    }

    // ---- saved curves ----

    internal void SaveUserCurveFrom(AxisChannelViewModel channel)
    {
        string? name = PromptName(SuggestName());
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        int[] points = channel.CurrentCurve();

        int existing = _userCurves.FindIndex(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0) _userCurves[existing] = new NamedCurve(_userCurves[existing].Name, points);
        else _userCurves.Add(new NamedCurve(name, points));

        string selected = existing >= 0 ? _userCurves[existing].Name : name;
        Brake.RefreshPresets(channel == Brake ? selected : null);
        Throttle.RefreshPresets(channel == Throttle ? selected : null);
        OnChannelChanged(this, EventArgs.Empty);
    }

    internal void DeleteUserCurve(int index)
    {
        if (index < 0 || index >= _userCurves.Count) return;
        _userCurves.RemoveAt(index);
        Brake.RefreshPresets();
        Throttle.RefreshPresets();
        OnChannelChanged(this, EventArgs.Empty);
    }

    private string Format(string key, int number) => string.Format(CultureInfo.CurrentCulture, _loc[key], number);

    private string SuggestName()
    {
        for (int n = 1; ; n++)
        {
            string candidate = Format("AxisCurves_DefaultCurveName", n);
            if (!_userCurves.Any(c => string.Equals(c.Name, candidate, StringComparison.OrdinalIgnoreCase))) return candidate;
        }
    }

    internal static bool IsValidCurveName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 40;

    private string? PromptName(string suggested)
    {
        if (PromptNameOverride is not null) return PromptNameOverride(suggested);
        string? result = null;
        Application? app = Application.Current;
        if (app is not null)
        {
            app.Dispatcher.Invoke(() =>
            {
                var dialog = new TextInputDialog(
                    _loc["Dialog_AxisCurve_NameTitle"],
                    _loc["Dialog_AxisCurve_NameLabel"],
                    suggested,
                    _loc["Dialog_AxisCurve_SaveAction"],
                    _loc["Common_Cancel"],
                    hintText: null,
                    errorText: _loc["Dialog_AxisCurve_NameInvalid"],
                    validator: IsValidCurveName)
                {
                    Owner = app.MainWindow,
                };
                if (dialog.ShowDialog() == true) result = dialog.EnteredName;
            });
        }

        return result;
    }
}

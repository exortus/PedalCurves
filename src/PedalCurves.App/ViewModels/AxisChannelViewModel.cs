using System.Collections.ObjectModel;
using AxisCurves.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PedalCurves.App.Localization;

namespace PedalCurves.App.ViewModels;

/// <summary>One built-in curve tile on the axis-curves page.</summary>
public sealed record AxisCurveTile(string Id, string Name, int[] Points);

/// <summary>
/// One pedal channel (brake or throttle) of the axis-curves page: which device axis feeds it,
/// calibration, curve and the vJoy axis it is sent to. Any user edit raises <see cref="Changed"/>.
/// </summary>
public sealed partial class AxisChannelViewModel : ObservableObject
{
    private readonly AxisCurvesViewModel _owner;
    private readonly List<AxisDeviceInfo> _devices = [];
    private List<AxisDescriptor> _axes = [];
    private bool _loading;

    private static readonly VJoyAxis[] OutputAxes =
    [
        VJoyAxis.X, VJoyAxis.Y, VJoyAxis.Z, VJoyAxis.Rx, VJoyAxis.Ry, VJoyAxis.Rz, VJoyAxis.Slider1, VJoyAxis.Slider2,
    ];

    private AxisSourceRef? _source;
    private AxisCalibration _calibration = new();
    private int[] _curvePoints = AxisCurve.LinearPoints();
    private VJoyAxis _outputAxis;
    private bool _enabled = true;
    private int _selectedDeviceIndex;
    private int _selectedAxisIndex = -1;
    private int _selectedOutputAxisIndex;
    private int _selectedPresetIndex;

    [ObservableProperty] private int _raw;
    [ObservableProperty] private double _inputPercent;
    [ObservableProperty] private double _curvePercent;
    [ObservableProperty] private int _markerRaw;
    [ObservableProperty] private int _markerAxis;
    [ObservableProperty] private bool _valid;
    [ObservableProperty] private string _statusText = string.Empty;
    [ObservableProperty] private string _statusKind = "muted";

    internal AxisChannelViewModel(string id, string titleKey, LocalizationService loc, AxisCurvesViewModel owner)
    {
        Id = id;
        TitleKey = titleKey;
        Loc = loc;
        _owner = owner;
        Tiles = new ObservableCollection<AxisCurveTile>();
        DeviceNames = new ObservableCollection<string>();
        AxisNames = new ObservableCollection<string>();
        OutputAxisNames = new ObservableCollection<string>(OutputAxes.Select(OutputAxisName));
        PresetItems = new ObservableCollection<string>();
        RebuildTiles();
        RebuildPresetItems();
        RebuildDeviceNames();
    }

    public string Id { get; }

    public string TitleKey { get; }

    public LocalizationService Loc { get; }

    public string Title => Loc[TitleKey];

    /// <summary>Raised after every user edit (not after loading a profile).</summary>
    public event EventHandler? Changed;

    public ObservableCollection<AxisCurveTile> Tiles { get; }

    public ObservableCollection<string> DeviceNames { get; }

    public ObservableCollection<string> AxisNames { get; }

    public ObservableCollection<string> OutputAxisNames { get; }

    public ObservableCollection<string> PresetItems { get; }

    // Constants the shared curve editor needs: it draws a 9-point user curve, the live marker sits at
    // (calibrated pedal position, curve output) on a 0..65535 scale, and dead zones are handled before the curve.
    public int EditorCurveMode => CurveMath.UserCurve;

    public int EditorSpan => AxisCurve.AxisMax;

    public int[] CurvePoints => _curvePoints;

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (SetProperty(ref _enabled, value)) RaiseChanged();
        }
    }

    public int SelectedDeviceIndex
    {
        get => _selectedDeviceIndex;
        set
        {
            if (_loading) return;
            if (!SetProperty(ref _selectedDeviceIndex, value)) return;
            OnDeviceChosen();
        }
    }

    public int SelectedAxisIndex
    {
        get => _selectedAxisIndex;
        set
        {
            if (_loading) return;
            if (!SetProperty(ref _selectedAxisIndex, value)) return;
            OnAxisChosen();
        }
    }

    public int SelectedOutputAxisIndex
    {
        get => _selectedOutputAxisIndex;
        set
        {
            if (_loading || value < 0 || value >= OutputAxes.Length) return;
            if (!SetProperty(ref _selectedOutputAxisIndex, value)) return;
            _outputAxis = OutputAxes[value];
            RaiseChanged();
        }
    }

    public int SelectedPresetIndex
    {
        get => _selectedPresetIndex;
        set
        {
            if (_loading) return;
            if (!SetProperty(ref _selectedPresetIndex, value)) return;
            if (value > 0 && value - 1 < _owner.UserCurves.Count)
                SetCurve((int[])_owner.UserCurves[value - 1].Points.Clone());
            OnPropertyChanged(nameof(CanDeletePreset));
        }
    }

    public bool CanDeletePreset => SelectedPresetIndex > 0;

    public int DeadzoneLow
    {
        get => _calibration.DeadzoneLowPercent;
        set
        {
            int v = Math.Clamp(value, 0, AxisCalibration.MaxDeadzonePercent);
            if (v == _calibration.DeadzoneLowPercent) return;
            _calibration = _calibration with { DeadzoneLowPercent = v };
            OnPropertyChanged();
            RaiseChanged();
        }
    }

    public int DeadzoneHigh
    {
        get => _calibration.DeadzoneHighPercent;
        set
        {
            int v = Math.Clamp(value, 0, AxisCalibration.MaxDeadzonePercent);
            if (v == _calibration.DeadzoneHighPercent) return;
            _calibration = _calibration with { DeadzoneHighPercent = v };
            OnPropertyChanged();
            RaiseChanged();
        }
    }

    public bool Invert
    {
        get => _calibration.Invert;
        set
        {
            if (value == _calibration.Invert) return;
            _calibration = _calibration with { Invert = value };
            OnPropertyChanged();
            RaiseChanged();
        }
    }

    public int RawReleased => _calibration.RawReleased;

    public int RawPressed => _calibration.RawPressed;

    public bool HasSource => _source is not null;

    // ---- profile <-> view model ----

    public AxisChannelProfile ToProfile() => new()
    {
        Id = Id,
        Enabled = _enabled,
        Source = _source,
        Calibration = _calibration,
        CurvePoints = (int[])_curvePoints.Clone(),
        OutputAxis = _outputAxis,
    };

    /// <summary>Shows a saved profile without raising <see cref="Changed"/>.</summary>
    internal void Load(AxisChannelProfile profile, IReadOnlyList<AxisDeviceInfo> devices)
    {
        _loading = true;
        try
        {
            _enabled = profile.Enabled;
            _source = profile.Source;
            _calibration = profile.Calibration;
            _curvePoints = AxisCurve.Sanitize(profile.CurvePoints);
            _outputAxis = profile.OutputAxis;
            _selectedOutputAxisIndex = Math.Max(0, Array.IndexOf(OutputAxes, profile.OutputAxis));
            SetDevicesCore(devices);
        }
        finally
        {
            _loading = false;
        }

        OnPropertyChanged(string.Empty);
    }

    /// <summary>Refreshes the device list (hot-plug), keeping the chosen source selected.</summary>
    internal void SetDevices(IReadOnlyList<AxisDeviceInfo> devices)
    {
        _loading = true;
        try
        {
            SetDevicesCore(devices);
        }
        finally
        {
            _loading = false;
        }

        OnPropertyChanged(nameof(SelectedDeviceIndex));
        OnPropertyChanged(nameof(SelectedAxisIndex));
        OnPropertyChanged(nameof(HasSource));
    }

    private void SetDevicesCore(IReadOnlyList<AxisDeviceInfo> devices)
    {
        _devices.Clear();
        _devices.AddRange(devices);
        RebuildDeviceNames();

        int deviceIndex = 0;
        if (_source is not null)
        {
            int found = _devices.FindIndex(d => _source.MatchesDevice(d));
            if (found >= 0) deviceIndex = found + 1;
        }

        _selectedDeviceIndex = deviceIndex;
        FillAxes(deviceIndex > 0 ? _devices[deviceIndex - 1] : null);
        _selectedAxisIndex = -1;
        if (_source is not null)
            _selectedAxisIndex = _axes.FindIndex(a => a.UsagePage == _source.UsagePage && a.Usage == _source.Usage);
        RebuildPresetItems();
    }

    private void RebuildDeviceNames()
    {
        DeviceNames.Clear();
        DeviceNames.Add(Loc["AxisCurves_NoDevice"]);
        foreach (AxisDeviceInfo d in _devices) DeviceNames.Add(d.DisplayName);
        // A chosen device that is currently unplugged stays visible as the (missing) source.
        if (_source is not null && !_devices.Any(d => _source.MatchesDevice(d)))
        {
            DeviceNames.Add(string.IsNullOrWhiteSpace(_source.ProductName)
                ? $"{_source.VendorId:X4}:{_source.ProductId:X4}"
                : _source.ProductName);
        }
    }

    private void FillAxes(AxisDeviceInfo? device)
    {
        _axes = device is null ? [] : device.Axes.ToList();
        AxisNames.Clear();
        foreach (AxisDescriptor a in _axes) AxisNames.Add(a.Name);
    }

    // ---- user choices ----

    private void OnDeviceChosen()
    {
        _loading = true;
        try
        {
            if (_selectedDeviceIndex <= 0 || _selectedDeviceIndex > _devices.Count)
            {
                _source = null;
                FillAxes(null);
                _selectedAxisIndex = -1;
            }
            else
            {
                AxisDeviceInfo device = _devices[_selectedDeviceIndex - 1];
                FillAxes(device);
                _selectedAxisIndex = _axes.Count > 0 ? 0 : -1;
                ApplyAxisChoice(device);
            }
        }
        finally
        {
            _loading = false;
        }

        OnPropertyChanged(nameof(SelectedAxisIndex));
        NotifyCalibrationChanged();
        OnPropertyChanged(nameof(HasSource));
        RaiseChanged();
    }

    private void OnAxisChosen()
    {
        if (_selectedDeviceIndex <= 0 || _selectedDeviceIndex > _devices.Count || _selectedAxisIndex < 0) return;
        ApplyAxisChoice(_devices[_selectedDeviceIndex - 1]);
        NotifyCalibrationChanged();
        OnPropertyChanged(nameof(HasSource));
        RaiseChanged();
    }

    private void ApplyAxisChoice(AxisDeviceInfo device)
    {
        if (_selectedAxisIndex < 0 || _selectedAxisIndex >= _axes.Count) return;
        AxisDescriptor axis = _axes[_selectedAxisIndex];
        _source = AxisSourceRef.From(device, axis);
        // A new axis starts with its full range; the user refines it with the calibration buttons.
        _calibration = _calibration with { RawReleased = axis.LogicalMin, RawPressed = axis.LogicalMax };
    }

    private void NotifyCalibrationChanged()
    {
        OnPropertyChanged(nameof(RawReleased));
        OnPropertyChanged(nameof(RawPressed));
    }

    [RelayCommand]
    private void SetReleased()
    {
        if (!Valid) return;
        _calibration = _calibration with { RawReleased = Raw };
        NotifyCalibrationChanged();
        RaiseChanged();
    }

    [RelayCommand]
    private void SetPressed()
    {
        if (!Valid) return;
        _calibration = _calibration with { RawPressed = Raw };
        NotifyCalibrationChanged();
        RaiseChanged();
    }

    // ---- curve ----

    [RelayCommand]
    private void ApplyTile(string? id)
    {
        int[]? points = id is null ? null : AxisCurvePresets.PointsFor(id);
        if (points is not null) SetCurve(points);
    }

    [RelayCommand]
    private void ResetCurve() => SetCurve(AxisCurve.LinearPoints());

    [RelayCommand]
    private void SavePreset() => _owner.SaveUserCurveFrom(this);

    [RelayCommand]
    private void DeletePreset()
    {
        if (SelectedPresetIndex > 0) _owner.DeleteUserCurve(SelectedPresetIndex - 1);
    }

    /// <summary>Called by the editor when a node was dragged or nudged. Always accepted.</summary>
    public bool TryCommitCurvePoint(int index, int value)
    {
        if (index < 0 || index >= AxisCurve.PointCount) return false;
        var next = (int[])_curvePoints.Clone();
        next[index] = Math.Clamp(value, 0, AxisCurve.AxisMax);
        SetCurve(next);
        return true;
    }

    internal void SetCurve(int[] points)
    {
        int[] clean = AxisCurve.Sanitize(points);
        if (AxisCurve.SamePoints(_curvePoints, clean)) return;
        _curvePoints = clean;
        OnPropertyChanged(nameof(CurvePoints));
        SyncPresetSelection();
        RaiseChanged();
    }

    internal int[] CurrentCurve() => (int[])_curvePoints.Clone();

    /// <summary>Rebuilds the saved-curve list after the shared collection changed; selects <paramref name="select"/> if given.</summary>
    internal void RefreshPresets(string? select = null)
    {
        _loading = true;
        try
        {
            RebuildPresetItems();
            _selectedPresetIndex = IndexOfPreset(select) ?? MatchingPresetIndex();
        }
        finally
        {
            _loading = false;
        }

        OnPropertyChanged(nameof(SelectedPresetIndex));
        OnPropertyChanged(nameof(CanDeletePreset));
    }

    internal void RefreshLocalizedText()
    {
        _loading = true;
        try
        {
            int device = _selectedDeviceIndex;
            int preset = _selectedPresetIndex;
            RebuildDeviceNames();
            RebuildTiles();
            RebuildPresetItems();
            _selectedDeviceIndex = device;
            _selectedPresetIndex = preset;
        }
        finally
        {
            _loading = false;
        }

        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(SelectedDeviceIndex));
        OnPropertyChanged(nameof(SelectedPresetIndex));
    }

    private void SyncPresetSelection()
    {
        int index = MatchingPresetIndex();
        if (index == _selectedPresetIndex) return;
        _loading = true;
        try
        {
            _selectedPresetIndex = index;
        }
        finally
        {
            _loading = false;
        }

        OnPropertyChanged(nameof(SelectedPresetIndex));
        OnPropertyChanged(nameof(CanDeletePreset));
    }

    private int MatchingPresetIndex()
    {
        for (int i = 0; i < _owner.UserCurves.Count; i++)
            if (AxisCurve.SamePoints(_owner.UserCurves[i].Points, _curvePoints)) return i + 1;
        return 0;
    }

    private int? IndexOfPreset(string? name)
    {
        if (name is null) return null;
        for (int i = 0; i < _owner.UserCurves.Count; i++)
            if (string.Equals(_owner.UserCurves[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i + 1;
        return null;
    }

    private void RebuildTiles()
    {
        Tiles.Clear();
        foreach (AxisCurvePresets.Preset p in AxisCurvePresets.BuiltIn)
            Tiles.Add(new AxisCurveTile(p.Id, Loc["AxisCurves_Preset_" + p.Id], p.Points));
    }

    private void RebuildPresetItems()
    {
        PresetItems.Clear();
        PresetItems.Add(Loc["AxisCurves_SavedCurves"]);
        foreach (NamedCurve c in _owner.UserCurves) PresetItems.Add(c.Name);
    }

    // ---- live values ----

    internal void UpdateLive(ChannelReading reading)
    {
        bool active = reading.Status == ChannelStatus.Active;
        Valid = active;
        Raw = reading.Raw;
        MarkerRaw = active ? reading.Input : 0;
        MarkerAxis = active ? reading.Curve : 0;
        InputPercent = active ? reading.Input * 100.0 / AxisCurve.AxisMax : 0;
        CurvePercent = active ? reading.Curve * 100.0 / AxisCurve.AxisMax : 0;
        (StatusText, StatusKind) = reading.Status switch
        {
            ChannelStatus.Active => (Loc["AxisCurves_Status_Active"], "ok"),
            ChannelStatus.NoSource => (Loc["AxisCurves_Status_NoSource"], "muted"),
            ChannelStatus.DeviceMissing => (Loc["AxisCurves_Status_DeviceMissing"], "danger"),
            ChannelStatus.AxisMissing => (Loc["AxisCurves_Status_AxisMissing"], "danger"),
            ChannelStatus.Disabled => (Loc["AxisCurves_Status_Disabled"], "muted"),
            _ => (Loc["AxisCurves_Status_Stopped"], "muted"),
        };
    }

    private void RaiseChanged()
    {
        if (_loading) return;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static string OutputAxisName(VJoyAxis axis) => axis switch
    {
        VJoyAxis.Slider1 => "Slider 1",
        VJoyAxis.Slider2 => "Slider 2",
        _ => axis.ToString(),
    };
}

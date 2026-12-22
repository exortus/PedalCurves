namespace AxisCurves.Core;

public enum ChannelStatus
{
    /// <summary>Engine not running.</summary>
    Stopped,

    /// <summary>Channel switched off in the profile.</summary>
    Disabled,

    /// <summary>No source axis chosen yet.</summary>
    NoSource,

    /// <summary>The chosen device is not connected.</summary>
    DeviceMissing,

    /// <summary>The device is connected but does not report the chosen axis.</summary>
    AxisMissing,

    /// <summary>Reading the device.</summary>
    Active,
}

/// <summary>Latest values of one channel, safe to poll from the UI thread.</summary>
/// <param name="Status">What the reader thread is doing for this channel.</param>
/// <param name="Raw">Raw device value.</param>
/// <param name="Input">Pedal position after calibration and dead zones, 0..65535.</param>
/// <param name="Curve">Value after the curve, 0..65535 (the scale the curve editor uses).</param>
public readonly record struct ChannelReading(ChannelStatus Status, int Raw, int Input, int Curve);

/// <summary>
/// Reads the axes of the configured devices, applies calibration and curve, and (when output is on)
/// forwards the result to a virtual joystick. One reader thread per physical device; the device is
/// re-opened automatically after it was unplugged.
/// </summary>
public sealed class AxisCurveEngine : IDisposable
{
    private const int ReadTimeoutMs = 100;

    private readonly IAxisDeviceProvider _provider;
    private readonly IVirtualJoystick _joystick;
    private readonly object _gate = new();
    private readonly object _joystickGate = new();

    private AxisProfile _profile = AxisProfile.CreateDefault();
    private volatile RuntimeConfig _runtime = RuntimeConfig.From(AxisProfile.CreateDefault());
    private ChannelState[] _states = CreateStates(AxisProfile.CreateDefault());
    private List<Worker> _workers = [];
    private bool _running;
    private volatile bool _outputOn;
    private int _configVersion;
    private bool _disposed;

    /// <summary>How long a reader waits before looking for a missing device again. Tests shorten it.</summary>
    internal int RetryDelayMs { get; set; } = 1500;

    public AxisCurveEngine(IAxisDeviceProvider provider, IVirtualJoystick joystick)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _joystick = joystick ?? throw new ArgumentNullException(nameof(joystick));
    }

    public bool IsRunning
    {
        get { lock (_gate) return _running; }
    }

    /// <summary>Lists the game controllers the engine could read. May take a moment on the first call.</summary>
    public IReadOnlyList<AxisDeviceInfo> ListDevices() => _provider.Enumerate();

    /// <summary>Whether the virtual joystick driver (vJoy) is installed.</summary>
    public bool IsVirtualJoystickAvailable()
    {
        lock (_joystickGate) return _joystick.IsDriverAvailable();
    }

    public bool IsOutputOn
    {
        get { lock (_gate) return _outputOn; }
    }

    public AxisProfile Profile
    {
        get { lock (_gate) return _profile; }
    }

    /// <summary>
    /// Applies a profile. Curve, calibration, output axis and enabled flag take effect immediately;
    /// a changed source or channel list reopens the devices.
    /// </summary>
    public void Apply(AxisProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        AxisProfile clean = profile.Sanitized();
        lock (_gate)
        {
            ThrowIfDisposed();
            bool sourcesChanged = !SameSources(_profile, clean);
            bool deviceChanged = _profile.VJoyDeviceId != clean.VJoyDeviceId;
            _profile = clean;
            _runtime = RuntimeConfig.From(clean);
            if (sourcesChanged || _states.Length != clean.Channels.Count)
                _states = CreateStates(clean);
            Interlocked.Increment(ref _configVersion);

            if (_running && sourcesChanged) RestartWorkers();
            if (_outputOn && deviceChanged)
            {
                // The target virtual device changed: re-acquire the new one.
                lock (_joystickGate) _joystick.Release();
                if (_joystick.Acquire(clean.VJoyDeviceId) != VirtualJoystickState.Ok) _outputOn = false;
            }
        }
    }

    public void Start()
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            if (_running) return;
            _running = true;
            RestartWorkers();
        }
    }

    public void Stop()
    {
        List<Worker> workers;
        lock (_gate)
        {
            if (!_running) return;
            _running = false;
            workers = _workers;
            _workers = [];
        }

        // Joined outside the lock: reader threads must never wait on it.
        StopWorkers(workers);
        lock (_gate) SetAllStatus(ChannelStatus.Stopped);
        DisableOutput();
    }

    /// <summary>Starts forwarding to the virtual joystick. Returns the reason when it cannot.</summary>
    public VirtualJoystickState EnableOutput()
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            if (_outputOn) return VirtualJoystickState.Ok;
            VirtualJoystickState state;
            lock (_joystickGate) state = _joystick.Acquire(_profile.VJoyDeviceId);
            if (state != VirtualJoystickState.Ok) return state;
            _outputOn = true;
            // Force every channel to be re-sent on its next processing pass.
            foreach (ChannelState s in _states) s.LastSent = -1;
            Interlocked.Increment(ref _configVersion);
            return VirtualJoystickState.Ok;
        }
    }

    public void DisableOutput()
    {
        lock (_gate)
        {
            if (!_outputOn) return;
            _outputOn = false;
            lock (_joystickGate)
            {
                foreach (AxisChannelProfile c in _profile.Channels)
                    if (_joystick.HasAxis(c.OutputAxis)) _joystick.SetAxis(c.OutputAxis, 0);
                _joystick.Release();
            }
        }
    }

    public ChannelReading GetReading(string channelId)
    {
        ChannelState[] states;
        lock (_gate) states = _states;
        foreach (ChannelState s in states)
            if (s.Id == channelId) return s.Snapshot();
        return new ChannelReading(ChannelStatus.NoSource, 0, 0, 0);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }

        Stop();
        DisableOutput();
        _joystick.Dispose();
    }

    // ---- workers ----

    private void RestartWorkers()
    {
        // Caller holds _gate.
        List<Worker> old = _workers;
        _workers = [];
        StopWorkers(old);

        var groups = new Dictionary<string, List<int>>();
        for (int i = 0; i < _profile.Channels.Count; i++)
        {
            AxisChannelProfile c = _profile.Channels[i];
            ChannelState state = _states[i];
            if (!c.Enabled) { state.SetStatus(ChannelStatus.Disabled); continue; }
            if (c.Source is null) { state.SetStatus(ChannelStatus.NoSource); continue; }
            state.SetStatus(ChannelStatus.DeviceMissing);
            string key = c.Source.DeviceKey;
            if (!groups.TryGetValue(key, out List<int>? list)) groups[key] = list = [];
            list.Add(i);
        }

        foreach (List<int> indices in groups.Values)
        {
            AxisSourceRef source = _profile.Channels[indices[0]].Source!;
            AxisSourceRef[] sources = indices.Select(n => _profile.Channels[n].Source!).ToArray();
            var worker = new Worker(source, sources, indices.ToArray(), _states);
            worker.Thread = new Thread(() => RunWorker(worker)) { IsBackground = true, Name = "AxisCurves reader" };
            _workers.Add(worker);
            worker.Thread.Start();
        }
    }

    private static void StopWorkers(List<Worker> workers)
    {
        foreach (Worker w in workers) w.Cancel.Cancel();
        foreach (Worker w in workers) w.Thread?.Join(2000);
    }

    private void RunWorker(Worker w)
    {
        try
        {
            CancellationToken ct = w.Cancel.Token;
            while (!ct.IsCancellationRequested)
            {
                IAxisInputDevice? device = null;
                try
                {
                    AxisDeviceInfo? info = FindDevice(w.Source);
                    if (info is null)
                    {
                        w.SetAll(ChannelStatus.DeviceMissing);
                    }
                    else
                    {
                        device = _provider.Open(info);
                        ReadLoop(w, device, ct);
                    }
                }
                catch (Exception) when (!ct.IsCancellationRequested)
                {
                    // Unplugged, access denied, driver hiccup: report as missing and retry.
                    w.SetAll(ChannelStatus.DeviceMissing);
                }
                finally
                {
                    device?.Dispose();
                }

                if (!ct.IsCancellationRequested)
                {
                    // A pedal that vanished while pressed must not stay pressed in the game.
                    ZeroOutputs(w);
                }

                if (ct.WaitHandle.WaitOne(RetryDelayMs)) break;
            }
        }
        catch (Exception)
        {
            // A reader thread must never take the application down.
            w.SetAll(ChannelStatus.DeviceMissing);
        }
    }

    private void ZeroOutputs(Worker w)
    {
        if (!_outputOn) return;
        RuntimeConfig runtime = _runtime;
        lock (_joystickGate)
        {
            foreach (int index in w.Channels)
            {
                if (index >= runtime.Channels.Length) continue;
                VJoyAxis axis = runtime.Channels[index].OutputAxis;
                if (_joystick.HasAxis(axis)) _joystick.SetAxis(axis, 0);
                w.States[index].LastSent = 0;
            }
        }
    }

    private AxisDeviceInfo? FindDevice(AxisSourceRef source)
    {
        foreach (AxisDeviceInfo d in _provider.Enumerate())
            if (source.MatchesDevice(d)) return d;
        return null;
    }

    private void ReadLoop(Worker w, IAxisInputDevice device, CancellationToken ct)
    {
        AxisDeviceInfo info = device.Info;
        var axisIndex = new int[w.Channels.Length];
        for (int k = 0; k < axisIndex.Length; k++)
        {
            axisIndex[k] = w.Sources[k].IndexIn(info);
            w.States[w.Channels[k]].SetStatus(axisIndex[k] < 0 ? ChannelStatus.AxisMissing : ChannelStatus.Active);
        }

        var values = new int[Math.Max(1, info.Axes.Count)];
        bool haveValues = false;
        int processedVersion = -1;

        while (!ct.IsCancellationRequested)
        {
            if (device.TryRead(values, ReadTimeoutMs))
            {
                haveValues = true;
                processedVersion = Volatile.Read(ref _configVersion);
                Process(w, axisIndex, values);
            }
            else if (haveValues && processedVersion != Volatile.Read(ref _configVersion))
            {
                // Settings changed while the pedal is idle: refresh the output from the last values.
                processedVersion = Volatile.Read(ref _configVersion);
                Process(w, axisIndex, values);
            }
        }
    }

    private void Process(Worker w, int[] axisIndex, int[] values)
    {
        RuntimeConfig runtime = _runtime;
        bool output = _outputOn;

        for (int k = 0; k < w.Channels.Length; k++)
        {
            int channelIndex = w.Channels[k];
            if (axisIndex[k] < 0 || channelIndex >= runtime.Channels.Length) continue;
            ChannelConfig config = runtime.Channels[channelIndex];
            ChannelState state = w.States[channelIndex];

            int raw = values[axisIndex[k]];
            double x = config.Calibration.Normalize(raw);
            double y = AxisCurve.Evaluate(config.Points, x);
            int curve65535 = (int)Math.Round(y * AxisCurve.AxisMax);
            int out32767 = (int)Math.Round(y * IVirtualJoystick.AxisMax);
            state.Update(raw, (int)Math.Round(x * AxisCurve.AxisMax), curve65535);

            if (!output || state.LastSent == out32767) continue;
            lock (_joystickGate)
            {
                if (_joystick.HasAxis(config.OutputAxis))
                {
                    _joystick.SetAxis(config.OutputAxis, out32767);
                    state.LastSent = out32767;
                }
            }
        }
    }

    // ---- helpers ----

    private void SetAllStatus(ChannelStatus status)
    {
        foreach (ChannelState s in _states) s.SetStatus(status);
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private static bool SameSources(AxisProfile a, AxisProfile b)
    {
        if (a.Channels.Count != b.Channels.Count) return false;
        for (int i = 0; i < a.Channels.Count; i++)
        {
            AxisChannelProfile x = a.Channels[i], y = b.Channels[i];
            if (x.Id != y.Id || x.Enabled != y.Enabled || !Equals(x.Source, y.Source)) return false;
        }

        return true;
    }

    private static ChannelState[] CreateStates(AxisProfile profile) =>
        profile.Channels.Select(c => new ChannelState(c.Id)).ToArray();

    private sealed record ChannelConfig(AxisCalibration Calibration, int[] Points, VJoyAxis OutputAxis);

    private sealed class RuntimeConfig
    {
        public required ChannelConfig[] Channels { get; init; }

        public static RuntimeConfig From(AxisProfile profile) => new()
        {
            Channels = profile.Channels
                .Select(c => new ChannelConfig(c.Calibration, (int[])c.CurvePoints.Clone(), c.OutputAxis))
                .ToArray(),
        };
    }

    private sealed class Worker(AxisSourceRef source, AxisSourceRef[] sources, int[] channels, ChannelState[] states)
    {
        public AxisSourceRef Source { get; } = source;
        public AxisSourceRef[] Sources { get; } = sources;
        public int[] Channels { get; } = channels;
        public ChannelState[] States { get; } = states;
        public CancellationTokenSource Cancel { get; } = new();
        public Thread? Thread { get; set; }

        public void SetAll(ChannelStatus status)
        {
            foreach (int index in Channels) States[index].SetStatus(status);
        }
    }

    private sealed class ChannelState(string id)
    {
        private int _status = (int)ChannelStatus.Stopped;
        private int _raw;
        private int _input;
        private int _output;

        public string Id { get; } = id;

        /// <summary>Last value written to the virtual joystick (-1 = nothing sent yet). Reader-thread only.</summary>
        public int LastSent { get; set; } = -1;

        public void SetStatus(ChannelStatus status) => Volatile.Write(ref _status, (int)status);

        public void Update(int raw, int input, int output)
        {
            Volatile.Write(ref _raw, raw);
            Volatile.Write(ref _input, input);
            Volatile.Write(ref _output, output);
        }

        public ChannelReading Snapshot() => new(
            (ChannelStatus)Volatile.Read(ref _status),
            Volatile.Read(ref _raw),
            Volatile.Read(ref _input),
            Volatile.Read(ref _output));
    }
}

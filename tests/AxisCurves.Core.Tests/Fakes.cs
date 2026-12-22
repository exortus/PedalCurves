using AxisCurves.Core;

namespace AxisCurves.Core.Tests;

internal sealed class FakeDevice(AxisDeviceInfo info) : IAxisInputDevice
{
    private readonly object _sync = new();
    private readonly Queue<int[]> _reports = new();
    private readonly SemaphoreSlim _signal = new(0);
    private bool _lost;

    public AxisDeviceInfo Info { get; } = info;

    public bool Disposed { get; private set; }

    public void Push(params int[] values)
    {
        lock (_sync) _reports.Enqueue(values);
        _signal.Release();
    }

    public void Unplug()
    {
        lock (_sync) _lost = true;
        _signal.Release();
    }

    public bool TryRead(Span<int> values, int timeoutMs)
    {
        if (!_signal.Wait(timeoutMs)) return false;
        lock (_sync)
        {
            if (_lost) throw new AxisDeviceLostException("unplugged");
            int[] report = _reports.Dequeue();
            report.AsSpan().CopyTo(values);
            return true;
        }
    }

    public void Dispose() => Disposed = true;
}

internal sealed class FakeProvider : IAxisDeviceProvider
{
    private readonly object _sync = new();
    private readonly List<AxisDeviceInfo> _present = [];
    private readonly Dictionary<string, FakeDevice> _open = new();

    public int OpenCount { get; private set; }

    public void Plug(AxisDeviceInfo info)
    {
        lock (_sync) _present.Add(info);
    }

    public void Unplug(string id)
    {
        lock (_sync) _present.RemoveAll(d => d.Id == id);
    }

    public FakeDevice? Current(string id)
    {
        lock (_sync) return _open.GetValueOrDefault(id);
    }

    public IReadOnlyList<AxisDeviceInfo> Enumerate()
    {
        lock (_sync) return _present.ToList();
    }

    public IAxisInputDevice Open(AxisDeviceInfo device)
    {
        lock (_sync)
        {
            OpenCount++;
            var fake = new FakeDevice(device);
            _open[device.Id] = fake;
            return fake;
        }
    }
}

internal sealed class FakeJoystick : IVirtualJoystick
{
    private readonly object _sync = new();
    private readonly Dictionary<VJoyAxis, int> _axes = new();

    public VirtualJoystickState AcquireResult { get; set; } = VirtualJoystickState.Ok;

    public bool Acquired { get; private set; }

    public int AcquiredDevice { get; private set; }

    public int SetCount { get; private set; }

    public int Released { get; private set; }

    public bool IsDriverAvailable() => true;

    public VirtualJoystickState Acquire(int deviceId)
    {
        if (AcquireResult != VirtualJoystickState.Ok) return AcquireResult;
        Acquired = true;
        AcquiredDevice = deviceId;
        return VirtualJoystickState.Ok;
    }

    public bool HasAxis(VJoyAxis axis) => true;

    public void SetAxis(VJoyAxis axis, int value)
    {
        lock (_sync)
        {
            _axes[axis] = value;
            SetCount++;
        }
    }

    public int? Get(VJoyAxis axis)
    {
        lock (_sync) return _axes.TryGetValue(axis, out int v) ? v : null;
    }

    public void Release()
    {
        Acquired = false;
        Released++;
    }

    public void Dispose()
    {
    }
}

internal static class Wait
{
    public static bool Until(Func<bool> condition, int timeoutMs = 5000)
    {
        DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < end)
        {
            if (condition()) return true;
            Thread.Sleep(5);
        }

        return condition();
    }
}

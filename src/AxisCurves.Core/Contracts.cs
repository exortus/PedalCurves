namespace AxisCurves.Core;

/// <summary>vJoy axis identifiers (HID usage ids, as used by vJoyInterface).</summary>
public enum VJoyAxis
{
    X = 0x30,
    Y = 0x31,
    Z = 0x32,
    Rx = 0x33,
    Ry = 0x34,
    Rz = 0x35,
    Slider1 = 0x36,
    Slider2 = 0x37,
}

/// <summary>One absolute axis reported by an input device.</summary>
public sealed record AxisDescriptor(int UsagePage, int Usage, string Name, int LogicalMin, int LogicalMax);

/// <summary>A game controller visible to the system, with the axes it reports.</summary>
public sealed record AxisDeviceInfo(
    string Id,
    int VendorId,
    int ProductId,
    string ProductName,
    string? SerialNumber,
    IReadOnlyList<AxisDescriptor> Axes)
{
    public string DisplayName =>
        string.IsNullOrWhiteSpace(ProductName)
            ? $"{VendorId:X4}:{ProductId:X4}"
            : $"{ProductName} ({VendorId:X4}:{ProductId:X4})";
}

/// <summary>Raised when an opened device disappears or fails while reading.</summary>
public sealed class AxisDeviceLostException : IOException
{
    public AxisDeviceLostException(string message) : base(message) { }

    public AxisDeviceLostException(string message, Exception inner) : base(message, inner) { }
}

public interface IAxisInputDevice : IDisposable
{
    AxisDeviceInfo Info { get; }

    /// <summary>
    /// Waits up to <paramref name="timeoutMs"/> for the next input report and updates
    /// <paramref name="values"/> (one entry per <see cref="AxisDeviceInfo.Axes"/> item, same order).
    /// Returns false when nothing arrived. Throws <see cref="AxisDeviceLostException"/> when the device is gone.
    /// </summary>
    bool TryRead(Span<int> values, int timeoutMs);
}

public interface IAxisDeviceProvider
{
    /// <summary>Lists game controllers that report at least one absolute axis.</summary>
    IReadOnlyList<AxisDeviceInfo> Enumerate();

    IAxisInputDevice Open(AxisDeviceInfo device);
}

public enum VirtualJoystickState
{
    Ok,
    DriverNotInstalled,
    DeviceNotConfigured,
    DeviceBusy,
    Failed,
}

public interface IVirtualJoystick : IDisposable
{
    /// <summary>Highest value accepted by <see cref="SetAxis"/>; vJoy uses 32767.</summary>
    const int AxisMax = 32767;

    /// <summary>Whether the driver is installed. Safe to call at any time, never throws.</summary>
    bool IsDriverAvailable();

    /// <summary>Takes ownership of the virtual device <paramref name="deviceId"/> (1..16).</summary>
    VirtualJoystickState Acquire(int deviceId);

    bool HasAxis(VJoyAxis axis);

    /// <summary>Sets an axis, <paramref name="value"/> in 0..<see cref="AxisMax"/>.</summary>
    void SetAxis(VJoyAxis axis, int value);

    void Release();
}

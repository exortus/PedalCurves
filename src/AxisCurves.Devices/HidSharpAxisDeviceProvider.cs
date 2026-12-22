using AxisCurves.Core;
using HidSharp;

namespace AxisCurves.Devices;

/// <summary>
/// Lists and reads game controllers (joysticks, gamepads, pedal boxes, DIY Arduino/STM32 devices)
/// through HidSharp. The axes are found by parsing each device's HID report descriptor, so any
/// standard HID game controller works without device-specific code.
/// </summary>
public sealed class HidSharpAxisDeviceProvider : IAxisDeviceProvider
{
    private readonly object _sync = new();
    private readonly Dictionary<string, Described?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<AxisDeviceInfo> Enumerate()
    {
        var result = new List<AxisDeviceInfo>();
        List<HidDevice> devices;
        try
        {
            devices = DeviceList.Local.GetHidDevices().ToList();
        }
        catch (Exception)
        {
            return result;
        }

        foreach (HidDevice device in devices)
        {
            Described? described = Describe(device);
            if (described is not null) result.Add(described.Info);
        }

        return result;
    }

    public IAxisInputDevice Open(AxisDeviceInfo info)
    {
        HidDevice? device = null;
        try
        {
            device = DeviceList.Local.GetHidDevices().FirstOrDefault(d => d.DevicePath == info.Id);
        }
        catch (Exception ex)
        {
            throw new AxisDeviceLostException("Could not list HID devices.", ex);
        }

        if (device is null) throw new AxisDeviceLostException($"{info.DisplayName} is not connected.");
        Described described = Describe(device) ?? throw new AxisDeviceLostException($"{info.DisplayName} has no readable axes.");

        try
        {
            HidStream stream = device.Open();
            return new HidSharpAxisDevice(described.Info, described.Layout, described.FieldForAxis, stream, device.GetMaxInputReportLength());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new AxisDeviceLostException($"Could not open {info.DisplayName}.", ex);
        }
    }

    private Described? Describe(HidDevice device)
    {
        string path = device.DevicePath;
        lock (_sync)
        {
            if (_cache.TryGetValue(path, out Described? cached)) return cached;
        }

        Described? described = null;
        try
        {
            HidInputLayout layout = HidReportDescriptorParser.Parse(device.GetRawReportDescriptor());
            if (layout.IsGameController && layout.Axes.Count > 0)
            {
                // One entry per distinct axis usage: a source is identified by (usage page, usage).
                var axes = new List<AxisDescriptor>();
                var fieldForAxis = new List<int>();
                for (int i = 0; i < layout.Axes.Count; i++)
                {
                    HidAxisField f = layout.Axes[i];
                    if (axes.Any(a => a.UsagePage == f.UsagePage && a.Usage == f.Usage)) continue;
                    axes.Add(new AxisDescriptor(f.UsagePage, f.Usage, HidUsage.AxisName(f.UsagePage, f.Usage), f.LogicalMin, f.LogicalMax));
                    fieldForAxis.Add(i);
                }

                var info = new AxisDeviceInfo(
                    path, device.VendorID, device.ProductID,
                    SafeString(device.GetProductName) ?? string.Empty,
                    SafeString(device.GetSerialNumber),
                    axes);
                described = new Described(info, layout, fieldForAxis.ToArray());
            }
        }
        catch (Exception)
        {
            // Some devices refuse to describe themselves; they are simply not offered.
        }

        lock (_sync) _cache[path] = described;
        return described;
    }

    private static string? SafeString(Func<string?> getter)
    {
        try
        {
            string? value = getter();
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private sealed record Described(AxisDeviceInfo Info, HidInputLayout Layout, int[] FieldForAxis);
}

internal sealed class HidSharpAxisDevice : IAxisInputDevice
{
    private readonly HidInputLayout _layout;
    private readonly int[] _fieldForAxis;
    private readonly HidStream _stream;
    private readonly byte[] _buffer;
    private readonly int[] _fieldValues;
    private bool _disposed;

    public HidSharpAxisDevice(AxisDeviceInfo info, HidInputLayout layout, int[] fieldForAxis, HidStream stream, int maxInputReportLength)
    {
        Info = info;
        _layout = layout;
        _fieldForAxis = fieldForAxis;
        _stream = stream;
        // Exactly one report per read: HidSharp forwards the array length to ReadFile, and a larger
        // buffer can return several reports glued together.
        _buffer = new byte[Math.Max(2, maxInputReportLength)];
        _fieldValues = new int[layout.Axes.Count];
    }

    public AxisDeviceInfo Info { get; }

    public bool TryRead(Span<int> values, int timeoutMs)
    {
        if (_disposed) throw new AxisDeviceLostException("Device closed.");
        try
        {
            _stream.ReadTimeout = timeoutMs;
            int read = _stream.Read(_buffer);
            if (read <= 0) return false;
            if (!_layout.TryExtract(_buffer.AsSpan(0, read), _fieldValues)) return false;
        }
        catch (TimeoutException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or UnauthorizedAccessException)
        {
            throw new AxisDeviceLostException("Lost connection to " + Info.DisplayName, ex);
        }

        for (int i = 0; i < _fieldForAxis.Length && i < values.Length; i++)
            values[i] = _fieldValues[_fieldForAxis[i]];
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _stream.Dispose(); } catch (Exception) { /* already gone */ }
    }
}

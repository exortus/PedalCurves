namespace AxisCurves.Core;

/// <summary>
/// Identifies the physical axis feeding a channel. A device is matched by vendor/product id
/// (plus serial number when it has one), never by its system path, which changes between ports.
/// </summary>
public sealed record AxisSourceRef
{
    public int VendorId { get; init; }
    public int ProductId { get; init; }
    public string? SerialNumber { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public int UsagePage { get; init; }
    public int Usage { get; init; }

    public bool MatchesDevice(AxisDeviceInfo device)
    {
        if (device.VendorId != VendorId || device.ProductId != ProductId) return false;
        if (string.IsNullOrEmpty(SerialNumber) || string.IsNullOrEmpty(device.SerialNumber)) return true;
        return string.Equals(SerialNumber, device.SerialNumber, StringComparison.Ordinal);
    }

    /// <summary>Same physical device (ignoring which axis).</summary>
    public string DeviceKey => $"{VendorId:X4}:{ProductId:X4}:{SerialNumber}";

    public static AxisSourceRef From(AxisDeviceInfo device, AxisDescriptor axis) => new()
    {
        VendorId = device.VendorId,
        ProductId = device.ProductId,
        SerialNumber = device.SerialNumber,
        ProductName = device.ProductName,
        UsagePage = axis.UsagePage,
        Usage = axis.Usage,
    };

    public int IndexIn(AxisDeviceInfo device)
    {
        for (int i = 0; i < device.Axes.Count; i++)
            if (device.Axes[i].UsagePage == UsagePage && device.Axes[i].Usage == Usage) return i;
        return -1;
    }
}

public sealed record AxisChannelProfile
{
    /// <summary>Stable id: "brake", "throttle".</summary>
    public string Id { get; init; } = string.Empty;

    public bool Enabled { get; init; } = true;

    public AxisSourceRef? Source { get; init; }

    public AxisCalibration Calibration { get; init; } = new();

    public int[] CurvePoints { get; init; } = AxisCurve.LinearPoints();

    public VJoyAxis OutputAxis { get; init; } = VJoyAxis.X;

    public AxisChannelProfile Sanitized() => this with
    {
        Calibration = (Calibration ?? new AxisCalibration()).Sanitized(),
        CurvePoints = AxisCurve.Sanitize(CurvePoints),
        OutputAxis = Enum.IsDefined(OutputAxis) ? OutputAxis : VJoyAxis.X,
    };
}

public sealed record NamedCurve(string Name, int[] Points);

/// <summary>Everything persisted by the axis-curves tool.</summary>
public sealed record AxisProfile
{
    public const int CurrentVersion = 1;
    public const string BrakeId = "brake";
    public const string ThrottleId = "throttle";

    public int Version { get; init; } = CurrentVersion;

    /// <summary>vJoy device number (1..16) that receives the processed axes.</summary>
    public int VJoyDeviceId { get; init; } = 1;

    /// <summary>Start sending to vJoy as soon as the app starts.</summary>
    public bool AutoStart { get; init; }

    public List<AxisChannelProfile> Channels { get; init; } = [];

    public List<NamedCurve> UserCurves { get; init; } = [];

    public static AxisProfile CreateDefault() => new()
    {
        Channels =
        [
            new AxisChannelProfile { Id = BrakeId, OutputAxis = VJoyAxis.Y },
            new AxisChannelProfile { Id = ThrottleId, OutputAxis = VJoyAxis.X },
        ],
    };

    public AxisChannelProfile? Channel(string id) => Channels.FirstOrDefault(c => c.Id == id);

    /// <summary>Repairs anything a hand-edited or older file could break; always returns a usable profile.</summary>
    public AxisProfile Sanitized()
    {
        var channels = new List<AxisChannelProfile>();
        foreach (AxisChannelProfile c in Channels ?? [])
        {
            if (c is null || string.IsNullOrWhiteSpace(c.Id) || channels.Any(x => x.Id == c.Id)) continue;
            channels.Add(c.Sanitized());
        }

        foreach (string id in new[] { BrakeId, ThrottleId })
            if (channels.All(c => c.Id != id))
                channels.Add(CreateDefault().Channel(id)!);

        var curves = new List<NamedCurve>();
        foreach (NamedCurve n in UserCurves ?? [])
        {
            if (n is null || string.IsNullOrWhiteSpace(n.Name) || !AxisCurve.IsValid(n.Points)) continue;
            if (curves.Any(x => string.Equals(x.Name, n.Name, StringComparison.OrdinalIgnoreCase))) continue;
            curves.Add(new NamedCurve(n.Name.Trim(), (int[])n.Points.Clone()));
        }

        return this with
        {
            Version = CurrentVersion,
            VJoyDeviceId = Math.Clamp(VJoyDeviceId, 1, 16),
            Channels = channels,
            UserCurves = curves,
        };
    }
}

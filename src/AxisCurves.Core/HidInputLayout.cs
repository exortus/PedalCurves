namespace AxisCurves.Core;

/// <summary>One absolute axis inside an input report.</summary>
public sealed record HidAxisField(
    int ReportId,
    int BitOffset,
    int BitSize,
    bool Signed,
    int LogicalMin,
    int LogicalMax,
    int UsagePage,
    int Usage,
    int ApplicationUsagePage,
    int ApplicationUsage);

/// <summary>
/// Where the absolute axes live inside the input reports of one HID device,
/// built from its report descriptor (see <see cref="HidReportDescriptorParser"/>).
/// </summary>
public sealed class HidInputLayout
{
    private readonly HidAxisField[] _fields;

    internal HidInputLayout(IEnumerable<HidAxisField> fields)
    {
        _fields = fields.ToArray();
    }

    public IReadOnlyList<HidAxisField> Axes => _fields;

    /// <summary>True when the device describes itself as a joystick, gamepad, multi-axis or simulation controller.</summary>
    public bool IsGameController =>
        _fields.Any(f => IsGameApplication(f.ApplicationUsagePage, f.ApplicationUsage));

    internal static bool IsGameApplication(int page, int usage) =>
        (page == HidUsage.GenericDesktop &&
         usage is HidUsage.Joystick or HidUsage.GamePad or HidUsage.MultiAxisController) ||
        page == HidUsage.SimulationControls;

    /// <summary>
    /// Reads the axes of one input report. <paramref name="report"/> follows the HidSharp layout:
    /// byte 0 is the report id (0 when the device does not use report ids), the data starts at byte 1.
    /// Only the axes present in that report are written to <paramref name="values"/> (index = position in
    /// <see cref="Axes"/>). Returns true when at least one value was updated.
    /// </summary>
    public bool TryExtract(ReadOnlySpan<byte> report, Span<int> values)
    {
        if (report.Length < 2 || values.Length < _fields.Length) return false;
        int reportId = report[0];
        ReadOnlySpan<byte> data = report[1..];
        bool any = false;
        for (int i = 0; i < _fields.Length; i++)
        {
            HidAxisField f = _fields[i];
            if (f.ReportId != reportId) continue;
            if ((f.BitOffset + f.BitSize + 7) / 8 > data.Length) continue;
            values[i] = ReadValue(data, f);
            any = true;
        }

        return any;
    }

    private static int ReadValue(ReadOnlySpan<byte> data, HidAxisField f)
    {
        uint raw = 0;
        for (int i = 0; i < f.BitSize; i++)
        {
            int bit = f.BitOffset + i;
            if (((data[bit >> 3] >> (bit & 7)) & 1) != 0) raw |= 1u << i;
        }

        if (f.Signed)
        {
            int shift = 32 - f.BitSize;
            return (int)(raw << shift) >> shift;
        }

        return (int)raw;
    }
}

public static class HidUsage
{
    public const int GenericDesktop = 0x01;
    public const int SimulationControls = 0x02;
    public const int Button = 0x09;

    public const int Joystick = 0x04;
    public const int GamePad = 0x05;
    public const int MultiAxisController = 0x08;

    public static string AxisName(int page, int usage)
    {
        if (page == GenericDesktop)
        {
            switch (usage)
            {
                case 0x30: return "X";
                case 0x31: return "Y";
                case 0x32: return "Z";
                case 0x33: return "Rx";
                case 0x34: return "Ry";
                case 0x35: return "Rz";
                case 0x36: return "Slider";
                case 0x37: return "Dial";
                case 0x38: return "Wheel";
            }
        }
        else if (page == SimulationControls)
        {
            switch (usage)
            {
                case 0xBA: return "Rudder";
                case 0xBB: return "Throttle";
                case 0xC4: return "Accelerator";
                case 0xC5: return "Brake";
                case 0xC6: return "Clutch";
                case 0xC8: return "Steering";
            }
        }

        return $"0x{page:X2}/0x{usage:X2}";
    }
}

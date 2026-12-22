using AxisCurves.Core;

namespace AxisCurves.Core.Tests;

public class HidReportDescriptorParserTests
{
    // Joystick: X, Y, Rx as 16-bit (logical max written as 0xFFFF in two bytes), then 8 buttons.
    private static readonly byte[] Joystick =
    [
        0x05, 0x01, 0x09, 0x04, 0xA1, 0x01,
        0x09, 0x30, 0x09, 0x31, 0x09, 0x33,
        0x15, 0x00, 0x26, 0xFF, 0xFF, 0x75, 0x10, 0x95, 0x03, 0x81, 0x02,
        0x05, 0x09, 0x19, 0x01, 0x29, 0x08, 0x15, 0x00, 0x25, 0x01, 0x75, 0x01, 0x95, 0x08, 0x81, 0x02,
        0xC0,
    ];

    // Two report ids: id 1 = X as 10 bits + 6 bits padding, id 2 = Y as signed 8 bits.
    private static readonly byte[] ReportIds =
    [
        0x05, 0x01, 0x09, 0x04, 0xA1, 0x01,
        0x85, 0x01, 0x09, 0x30, 0x15, 0x00, 0x26, 0xFF, 0x03, 0x75, 0x0A, 0x95, 0x01, 0x81, 0x02,
        0x75, 0x06, 0x95, 0x01, 0x81, 0x03,
        0x85, 0x02, 0x09, 0x31, 0x15, 0x81, 0x25, 0x7F, 0x75, 0x08, 0x95, 0x01, 0x81, 0x02,
        0xC0,
    ];

    // Mouse: buttons, then relative X, Y, wheel.
    private static readonly byte[] Mouse =
    [
        0x05, 0x01, 0x09, 0x02, 0xA1, 0x01, 0x09, 0x01, 0xA1, 0x00,
        0x05, 0x09, 0x19, 0x01, 0x29, 0x03, 0x15, 0x00, 0x25, 0x01, 0x95, 0x03, 0x75, 0x01, 0x81, 0x02,
        0x95, 0x01, 0x75, 0x05, 0x81, 0x03,
        0x05, 0x01, 0x09, 0x30, 0x09, 0x31, 0x09, 0x38, 0x15, 0x81, 0x25, 0x7F, 0x75, 0x08, 0x95, 0x03, 0x81, 0x06,
        0xC0, 0xC0,
    ];

    // Simulation controls pedal: Accelerator and Brake, 8 bits each.
    private static readonly byte[] SimPedals =
    [
        0x05, 0x02, 0x09, 0x02, 0xA1, 0x01,
        0x09, 0xC4, 0x09, 0xC5,
        0x15, 0x00, 0x26, 0xFF, 0x00, 0x75, 0x08, 0x95, 0x02, 0x81, 0x02,
        0xC0,
    ];

    [Fact]
    public void Joystick_FindsThreeAxesAndIgnoresButtons()
    {
        HidInputLayout layout = HidReportDescriptorParser.Parse(Joystick);

        Assert.Equal(3, layout.Axes.Count);
        Assert.Equal(0x30, layout.Axes[0].Usage);
        Assert.Equal(0x31, layout.Axes[1].Usage);
        Assert.Equal(0x33, layout.Axes[2].Usage);
        Assert.Equal(16, layout.Axes[2].BitSize);
        Assert.Equal(32, layout.Axes[2].BitOffset);
        Assert.True(layout.IsGameController);
    }

    [Fact]
    public void Joystick_UnsignedSixteenBitMaximumIsNotReadAsMinusOne()
    {
        HidInputLayout layout = HidReportDescriptorParser.Parse(Joystick);

        Assert.Equal(0, layout.Axes[0].LogicalMin);
        Assert.Equal(65535, layout.Axes[0].LogicalMax);
        Assert.False(layout.Axes[0].Signed);
    }

    [Fact]
    public void Joystick_ExtractsValuesLittleEndian()
    {
        HidInputLayout layout = HidReportDescriptorParser.Parse(Joystick);
        byte[] report = [0x00, 0xE8, 0x03, 0xFF, 0xFF, 0x34, 0x12, 0b0000_0101];
        var values = new int[3];

        Assert.True(layout.TryExtract(report, values));

        Assert.Equal(1000, values[0]);
        Assert.Equal(65535, values[1]);
        Assert.Equal(0x1234, values[2]);
    }

    [Fact]
    public void ReportIds_AreSeparatedAndOnlyTheirAxesUpdate()
    {
        HidInputLayout layout = HidReportDescriptorParser.Parse(ReportIds);
        Assert.Equal(2, layout.Axes.Count);
        Assert.Equal(1, layout.Axes[0].ReportId);
        Assert.Equal(10, layout.Axes[0].BitSize);
        Assert.Equal(2, layout.Axes[1].ReportId);

        var values = new int[2];
        Assert.True(layout.TryExtract(new byte[] { 0x01, 0xAB, 0x02 }, values));
        Assert.Equal(0x2AB, values[0]);
        Assert.Equal(0, values[1]);

        Assert.True(layout.TryExtract(new byte[] { 0x02, 0x9C }, values));
        Assert.Equal(0x2AB, values[0]);
        Assert.Equal(-100, values[1]);
        Assert.True(layout.Axes[1].Signed);
    }

    [Fact]
    public void Mouse_HasNoAbsoluteAxesAndIsNotAGameController()
    {
        HidInputLayout layout = HidReportDescriptorParser.Parse(Mouse);

        Assert.Empty(layout.Axes);
        Assert.False(layout.IsGameController);
    }

    [Fact]
    public void SimulationPedals_AreNamedAndDetected()
    {
        HidInputLayout layout = HidReportDescriptorParser.Parse(SimPedals);

        Assert.Equal(2, layout.Axes.Count);
        Assert.Equal("Accelerator", HidUsage.AxisName(layout.Axes[0].UsagePage, layout.Axes[0].Usage));
        Assert.Equal("Brake", HidUsage.AxisName(layout.Axes[1].UsagePage, layout.Axes[1].Usage));
        Assert.Equal(255, layout.Axes[1].LogicalMax);
        Assert.True(layout.IsGameController);

        var values = new int[2];
        Assert.True(layout.TryExtract(new byte[] { 0x00, 0x40, 0xFF }, values));
        Assert.Equal(0x40, values[0]);
        Assert.Equal(255, values[1]);
    }

    [Fact]
    public void ConstantPadding_ShiftsTheOffsetOfTheNextField()
    {
        byte[] descriptor =
        [
            0x05, 0x01, 0x09, 0x04, 0xA1, 0x01,
            0x75, 0x08, 0x95, 0x01, 0x81, 0x03,
            0x09, 0x30, 0x15, 0x00, 0x26, 0xFF, 0x00, 0x75, 0x08, 0x95, 0x01, 0x81, 0x02,
            0xC0,
        ];
        HidInputLayout layout = HidReportDescriptorParser.Parse(descriptor);

        Assert.Single(layout.Axes);
        Assert.Equal(8, layout.Axes[0].BitOffset);
        var values = new int[1];
        Assert.True(layout.TryExtract(new byte[] { 0x00, 0x00, 0x7F }, values));
        Assert.Equal(127, values[0]);
    }

    [Fact]
    public void OneByteUnsignedMaximum_IsReadAs255()
    {
        byte[] descriptor =
        [
            0x05, 0x01, 0x09, 0x04, 0xA1, 0x01,
            0x09, 0x30, 0x15, 0x00, 0x25, 0xFF, 0x75, 0x08, 0x95, 0x01, 0x81, 0x02,
            0xC0,
        ];
        HidInputLayout layout = HidReportDescriptorParser.Parse(descriptor);

        Assert.Equal(255, layout.Axes[0].LogicalMax);
    }

    [Fact]
    public void ShortOrWrongReports_AreRejectedWithoutThrowing()
    {
        HidInputLayout layout = HidReportDescriptorParser.Parse(Joystick);
        var values = new int[3];

        Assert.False(layout.TryExtract(ReadOnlySpan<byte>.Empty, values));
        Assert.False(layout.TryExtract(new byte[] { 0x00 }, values));
        Assert.False(layout.TryExtract(new byte[] { 0x07, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06 }, values));
        // Truncated data: the axes that do not fit are left alone.
        Assert.True(layout.TryExtract(new byte[] { 0x00, 0x10, 0x00, 0x20 }, values));
        Assert.Equal(0x10, values[0]);
        Assert.Equal(0, values[2]);
    }

    [Fact]
    public void GarbageAndTruncatedDescriptors_DoNotThrow()
    {
        HidInputLayout empty = HidReportDescriptorParser.Parse(ReadOnlySpan<byte>.Empty);
        Assert.Empty(empty.Axes);

        byte[] truncated = Joystick[..20];
        HidReportDescriptorParser.Parse(truncated);

        byte[] garbage = [0xFE, 0xFF, 0x01, 0x02, 0xA1, 0x03, 0x77, 0x95];
        HidReportDescriptorParser.Parse(garbage);
    }

    [Fact]
    public void AxisName_KnowsCommonAxesAndFallsBackToHex()
    {
        Assert.Equal("Rx", HidUsage.AxisName(HidUsage.GenericDesktop, 0x33));
        Assert.Equal("Slider", HidUsage.AxisName(HidUsage.GenericDesktop, 0x36));
        Assert.Equal("0x0A/0x05", HidUsage.AxisName(0x0A, 0x05));
    }
}

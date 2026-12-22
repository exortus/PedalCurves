namespace AxisCurves.Core;

/// <summary>
/// Minimal HID report descriptor reader: finds the absolute axes (Generic Desktop X..Wheel and
/// Simulation Controls) of the input reports. Buttons, hats, relative axes (mice) and padding are skipped.
/// </summary>
public static class HidReportDescriptorParser
{
    private const int MaxAxisBits = 31;

    public static HidInputLayout Parse(ReadOnlySpan<byte> descriptor)
    {
        var fields = new List<HidAxisField>();
        var globals = new GlobalState();
        var globalStack = new Stack<GlobalState>();
        var local = new LocalState();
        var bitOffsets = new Dictionary<int, int>();
        var collections = new Stack<(int Page, int Usage, bool IsApplication)>();

        int i = 0;
        while (i < descriptor.Length)
        {
            byte prefix = descriptor[i++];
            if (prefix == 0xFE)
            {
                // Long item: length byte, tag byte, then data. Nothing we need.
                if (i >= descriptor.Length) break;
                i += 1 + descriptor[i];
                continue;
            }

            int sizeCode = prefix & 0x03;
            int size = sizeCode == 3 ? 4 : sizeCode;
            int type = (prefix >> 2) & 0x03;
            int tag = prefix >> 4;
            if (i + size > descriptor.Length) break;

            uint unsignedData = 0;
            for (int b = 0; b < size; b++) unsignedData |= (uint)descriptor[i + b] << (8 * b);
            int signedData = size switch
            {
                0 => 0,
                1 => (sbyte)unsignedData,
                2 => (short)unsignedData,
                _ => (int)unsignedData,
            };
            i += size;

            switch (type)
            {
                case 1: // Global
                    switch (tag)
                    {
                        case 0: globals.UsagePage = (int)unsignedData; break;
                        case 1: globals.LogicalMin = signedData; globals.LogicalMinSize = size; break;
                        case 2: globals.LogicalMax = signedData; globals.LogicalMaxSize = size; globals.LogicalMaxRaw = unsignedData; break;
                        case 7: globals.ReportSize = (int)unsignedData; break;
                        case 8: globals.ReportId = (int)unsignedData; break;
                        case 9: globals.ReportCount = (int)unsignedData; break;
                        case 10: globalStack.Push(globals.Clone()); break;
                        case 11:
                            if (globalStack.Count > 0) globals = globalStack.Pop();
                            break;
                    }

                    break;

                case 2: // Local
                    switch (tag)
                    {
                        case 0: local.Usages.Add(ResolveUsage(globals.UsagePage, unsignedData, size)); break;
                        case 1: local.UsageMin = ResolveUsage(globals.UsagePage, unsignedData, size); break;
                        case 2: local.UsageMax = ResolveUsage(globals.UsagePage, unsignedData, size); break;
                    }

                    break;

                case 0: // Main
                    switch (tag)
                    {
                        case 8: // Input
                            AddInput(fields, globals, local, bitOffsets, collections, (int)unsignedData);
                            break;
                        case 10: // Collection
                        {
                            (int Page, int Usage) usage = local.Usages.Count > 0 ? local.Usages[0] : (globals.UsagePage, 0);
                            bool application = (int)unsignedData == 1 && collections.Count == 0;
                            collections.Push((usage.Page, usage.Usage, application));
                            break;
                        }

                        case 12: // End collection
                            if (collections.Count > 0) collections.Pop();
                            break;
                    }

                    local = new LocalState();
                    break;
            }
        }

        return new HidInputLayout(fields);
    }

    private static (int Page, int Usage) ResolveUsage(int currentPage, uint value, int size)
        => size == 4 ? ((int)(value >> 16), (int)(value & 0xFFFF)) : (currentPage, (int)value);

    private static void AddInput(
        List<HidAxisField> fields,
        GlobalState g,
        LocalState l,
        Dictionary<int, int> bitOffsets,
        Stack<(int Page, int Usage, bool IsApplication)> collections,
        int flags)
    {
        bitOffsets.TryGetValue(g.ReportId, out int offset);
        bool constant = (flags & 0x01) != 0;
        bool variable = (flags & 0x02) != 0;
        bool relative = (flags & 0x04) != 0;

        if (!constant && variable && !relative && g.ReportSize >= 2 && g.ReportSize <= MaxAxisBits)
        {
            (int Page, int Usage) app = FindApplication(collections);
            for (int n = 0; n < g.ReportCount; n++)
            {
                if (!TryUsageFor(l, n, out (int Page, int Usage) usage) || !IsAxisUsage(usage.Page, usage.Usage)) continue;
                int min = g.LogicalMin;
                int max = g.LogicalMax;
                // Some descriptors write an unsigned 8/16-bit maximum with a signed-sized item.
                if (min >= 0 && max < min && g.LogicalMaxSize is 1 or 2)
                    max = (int)g.LogicalMaxRaw;
                fields.Add(new HidAxisField(
                    g.ReportId, offset + n * g.ReportSize, g.ReportSize, min < 0, min, max,
                    usage.Page, usage.Usage, app.Page, app.Usage));
            }
        }

        bitOffsets[g.ReportId] = offset + g.ReportCount * g.ReportSize;
    }

    private static (int Page, int Usage) FindApplication(Stack<(int Page, int Usage, bool IsApplication)> collections)
    {
        foreach ((int page, int usage, bool isApplication) in collections)
            if (isApplication) return (page, usage);
        return (0, 0);
    }

    private static bool TryUsageFor(LocalState l, int index, out (int Page, int Usage) usage)
    {
        if (l.Usages.Count > 0)
        {
            usage = l.Usages[Math.Min(index, l.Usages.Count - 1)];
            return true;
        }

        if (l.UsageMin is { } min && l.UsageMax is { } max)
        {
            usage = (min.Page, Math.Min(min.Usage + index, max.Usage));
            return true;
        }

        usage = default;
        return false;
    }

    private static bool IsAxisUsage(int page, int usage) =>
        (page == HidUsage.GenericDesktop && usage >= 0x30 && usage <= 0x38) ||
        page == HidUsage.SimulationControls;

    private sealed class GlobalState
    {
        public int UsagePage;
        public int LogicalMin;
        public int LogicalMinSize;
        public int LogicalMax;
        public int LogicalMaxSize;
        public uint LogicalMaxRaw;
        public int ReportSize;
        public int ReportId;
        public int ReportCount;

        public GlobalState Clone() => (GlobalState)MemberwiseClone();
    }

    private sealed class LocalState
    {
        public List<(int Page, int Usage)> Usages { get; } = [];
        public (int Page, int Usage)? UsageMin;
        public (int Page, int Usage)? UsageMax;
    }
}

namespace TaskbarStats.Metrics;

internal sealed unsafe class RamCollector : IDisposable
{
    private nint _lowMemory = Native.CreateMemoryResourceNotification(0); // LowMemoryResourceNotification
    private readonly string? _name = Hardware.Ram();
    private double _pageFile;
    private ProcessStat[] _top = [];

    public RamStats Sample(ProcessTable processes, bool details)
    {
        var memory = new Native.MemoryStatusEx { Length = (uint)sizeof(Native.MemoryStatusEx) };
        if (Native.GlobalMemoryStatusEx(&memory) == 0) throw new InvalidOperationException("GlobalMemoryStatusEx failed");
        Native.PerformanceInformation info;
        if (Native.GetPerformanceInfo(&info, (uint)sizeof(Native.PerformanceInformation)) == 0)
            throw new InvalidOperationException("GetPerformanceInfo failed");

        double pageSize = info.PageSize;
        double used = memory.TotalPhys - memory.AvailPhys;
        // Clamped so that App + Wired + Compressed is always Used.
        double wired = Math.Min(used, info.KernelNonpaged * pageSize);
        double compressed = Math.Min(used - wired, processes.CompressedBytes);
        double commit = info.CommitLimit > 0 ? 100.0 * info.CommitTotal / info.CommitLimit : 0;

        int state;
        bool low = _lowMemory != 0 && Native.QueryMemoryResourceNotification(_lowMemory, &state) != 0 && state != 0;
        var pressure = low ? MemoryPressure.Critical
            : used >= 0.85 * memory.TotalPhys || commit >= 85 ? MemoryPressure.Warning
            : MemoryPressure.Normal;

        if (details)
        {
            _pageFile = PageFilePages() * pageSize;
            Tops(processes);
        }
        return new RamStats
        {
            Name = _name,
            Used = used,
            App = used - wired - compressed,
            Wired = wired,
            Compressed = compressed,
            Free = memory.AvailPhys,
            Swap = _pageFile,
            PressurePercent = commit,
            Pressure = pressure,
            Top = _top,
        };
    }

    public ProcessStat[] Tops(ProcessTable processes) => _top = processes.Top(8, p => p.PrivateBytes);

    private static double PageFilePages()
    {
        const int size = 8192;
        byte* buffer = stackalloc byte[size];
        int length;
        // SystemPageFileInformation: NextEntryOffset 0, TotalSize 4, TotalInUse 8.
        if (Native.NtQuerySystemInformation(18, buffer, size, &length) != 0 || length == 0) return 0;
        double pages = 0;
        uint next;
        do
        {
            pages += *(uint*)(buffer + 8);
            next = *(uint*)buffer;
            buffer += next;
        } while (next != 0);
        return pages;
    }

    public void Dispose()
    {
        if (_lowMemory != 0) Native.CloseHandle(_lowMemory);
        _lowMemory = 0;
    }
}

using System.Runtime.InteropServices;

namespace TaskbarStats.Metrics;

internal sealed class RamCollector : IDisposable
{
    private nint _lowMemory = Native.CreateMemoryResourceNotification(0); // LowMemoryResourceNotification

    private readonly string? _name = Hardware.Ram();

    public RamStats Sample(ProcessTable processes)
    {
        var memory = new Native.MemoryStatusEx { Length = (uint)Marshal.SizeOf<Native.MemoryStatusEx>() };
        if (!Native.GlobalMemoryStatusEx(ref memory)) throw new InvalidOperationException("GlobalMemoryStatusEx failed");
        if (!Native.GetPerformanceInfo(out var info, (uint)Marshal.SizeOf<Native.PerformanceInformation>()))
            throw new InvalidOperationException("GetPerformanceInfo failed");

        double pageSize = info.PageSize;
        double used = memory.TotalPhys - memory.AvailPhys;
        // Clamped so that App + Wired + Compressed is always Used.
        double wired = Math.Min(used, info.KernelNonpaged * pageSize);
        double compressed = Math.Min(used - wired, processes.CompressedBytes);
        double commit = info.CommitLimit > 0 ? 100.0 * info.CommitTotal / info.CommitLimit : 0;

        bool low = _lowMemory != 0 && Native.QueryMemoryResourceNotification(_lowMemory, out bool state) && state;
        var pressure = low ? MemoryPressure.Critical
            : used >= 0.85 * memory.TotalPhys || commit >= 85 ? MemoryPressure.Warning
            : MemoryPressure.Normal;

        return new RamStats
        {
            Name = _name,
            Used = used,
            App = used - wired - compressed,
            Wired = wired,
            Compressed = compressed,
            Free = memory.AvailPhys,
            Swap = PageFilePages() * pageSize,
            PressurePercent = commit,
            Pressure = pressure,
            Top = processes.Top(8, p => p.PrivateBytes),
        };
    }

    private static double PageFilePages()
    {
        const int size = 65536;
        nint buffer = Marshal.AllocHGlobal(size);
        try
        {
            // SystemPageFileInformation: NextEntryOffset 0, TotalSize 4, TotalInUse 8.
            if (Native.NtQuerySystemInformation(18, buffer, size, out int length) != 0 || length == 0) return 0;
            double pages = 0;
            int offset = 0, next;
            do
            {
                pages += (uint)Marshal.ReadInt32(buffer, offset + 8);
                next = Marshal.ReadInt32(buffer, offset);
                offset += next;
            } while (next != 0);
            return pages;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public void Dispose()
    {
        if (_lowMemory != 0) Native.CloseHandle(_lowMemory);
        _lowMemory = 0;
    }
}

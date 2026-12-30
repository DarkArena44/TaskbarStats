using System.Runtime.InteropServices;

namespace TaskbarStats.Metrics;

internal sealed class CpuCollector
{
    private const int EntrySize = 48; // SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION
    private readonly Pdh _pdh;
    private readonly string? _name = Hardware.Cpu();
    private readonly Clock _clock = new();
    private readonly Dictionary<int, byte> _classes;
    private (long Idle, long Kernel, long User)[] _previous = [];
    private double _load1, _load5, _load15;
    private bool _loadStarted;

    public CpuCollector(Pdh pdh)
    {
        _pdh = pdh;
        _classes = ReadEfficiencyClasses();
    }

    // shortcut: processor group 0 only (64 threads), use the Ex calls if a bigger PC matters
    private static Dictionary<int, byte> ReadEfficiencyClasses()
    {
        var classes = new Dictionary<int, byte>();
        uint length = 0;
        Native.GetLogicalProcessorInformationEx(0, 0, ref length); // RelationProcessorCore
        if (length == 0) return classes;
        nint buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (!Native.GetLogicalProcessorInformationEx(0, buffer, ref length)) return classes;
            for (int offset = 0; offset < (int)length; offset += Marshal.ReadInt32(buffer, offset + 4))
            {
                if (Marshal.ReadInt16(buffer, offset + 40) != 0) continue; // group
                byte efficiencyClass = Marshal.ReadByte(buffer, offset + 9);
                long mask = Marshal.ReadInt64(buffer, offset + 32);
                for (int i = 0; i < 64; i++)
                    if ((mask & (1L << i)) != 0) classes[i] = efficiencyClass;
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return classes;
    }

    private static (long Idle, long Kernel, long User)[] ReadTimes()
    {
        const int size = 64 * EntrySize;
        nint buffer = Marshal.AllocHGlobal(size);
        try
        {
            int status = Native.NtQuerySystemInformation(8, buffer, size, out int length);
            if (status != 0) throw new InvalidOperationException($"NtQuerySystemInformation 0x{status:X8}");
            var times = new (long, long, long)[length / EntrySize];
            for (int i = 0; i < times.Length; i++)
                times[i] = (Marshal.ReadInt64(buffer, i * EntrySize), Marshal.ReadInt64(buffer, i * EntrySize + 8),
                    Marshal.ReadInt64(buffer, i * EntrySize + 16));
            return times;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public CpuStats Sample(ProcessTable processes)
    {
        var times = ReadTimes();
        bool hasPrevious = _previous.Length == times.Length;

        var performance = _pdh.Read(@"\Processor Information(*)\% Processor Performance").ToDictionary(x => x.Name, x => x.Value);
        var frequencies = new Dictionary<int, double>();
        foreach (var (name, mhz) in _pdh.Read(@"\Processor Information(*)\Processor Frequency"))
        {
            // Instances are "group,number"; totals end with "_Total".
            if (name.StartsWith("0,") && int.TryParse(name.AsSpan(2), out int n) && performance.TryGetValue(name, out double percent))
                frequencies[n] = mhz * percent / 100;
        }

        int lowest = _classes.Count > 0 ? _classes.Values.Min() : 0;
        bool hybrid = _classes.Count > 0 && _classes.Values.Max() != lowest;

        var cores = new List<(CoreLoad Core, double Mhz)>(times.Length);
        long allKernel = 0, allUser = 0, allIdle = 0;
        for (int i = 0; i < times.Length; i++)
        {
            double load = 0;
            if (hasPrevious)
            {
                long idle = Math.Max(0, times[i].Idle - _previous[i].Idle);
                long kernel = Math.Max(0, times[i].Kernel - _previous[i].Kernel); // includes idle
                long user = Math.Max(0, times[i].User - _previous[i].User);
                allIdle += idle;
                allKernel += kernel;
                allUser += user;
                if (kernel + user > 0) load = Math.Clamp(100.0 * (kernel + user - idle) / (kernel + user), 0, 100);
            }
            bool efficiency = hybrid && _classes.TryGetValue(i, out byte c) && c == lowest;
            cores.Add((new CoreLoad(load, efficiency), frequencies.GetValueOrDefault(i)));
        }
        _previous = times;

        double span = allKernel + allUser;
        double system = span > 0 ? Math.Clamp(100 * (allKernel - allIdle) / span, 0, 100) : 0;
        double userPercent = span > 0 ? Math.Clamp(100 * allUser / span, 0, 100) : 0;
        double total = Math.Min(100, system + userPercent);

        if (hasPrevious)
        {
            var queue = _pdh.Read(@"\System\Processor Queue Length");
            double sample = total / 100 * times.Length + (queue.Count > 0 ? queue[0].Value : 0);
            double seconds = _clock.Lap();
            if (!_loadStarted)
            {
                _load1 = _load5 = _load15 = sample;
                _loadStarted = true;
            }
            else
            {
                _load1 = Average(_load1, sample, seconds, 60);
                _load5 = Average(_load5, sample, seconds, 300);
                _load15 = Average(_load15, sample, seconds, 900);
            }
        }

        return new CpuStats
        {
            Name = _name,
            Total = total,
            System = system,
            User = userPercent,
            Uptime = TimeSpan.FromMilliseconds(Environment.TickCount64),
            Cores = cores.Select(x => x.Core).OrderByDescending(x => x.IsEfficiency).ToArray(),
            FrequencyMHz = frequencies.Count > 0 ? frequencies.Values.Average() : 0,
            Efficiency = hybrid ? Group(cores, true) : null,
            Performance = hybrid ? Group(cores, false) : null,
            Load1 = _load1,
            Load5 = _load5,
            Load15 = _load15,
            Top = processes.Top(8, p => p.Cpu),
        };
    }

    private static double Average(double previous, double sample, double seconds, double period)
    {
        double factor = Math.Exp(-seconds / period);
        return previous * factor + sample * (1 - factor);
    }

    private static CoreGroup? Group(List<(CoreLoad Core, double Mhz)> cores, bool efficiency)
    {
        var group = cores.Where(x => x.Core.IsEfficiency == efficiency).ToList();
        return group.Count > 0 ? new CoreGroup(group.Average(x => x.Core.Load), group.Average(x => x.Mhz)) : null;
    }
}

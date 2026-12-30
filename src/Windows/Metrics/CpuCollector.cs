using System.Runtime.InteropServices;

namespace TaskbarStats.Metrics;

internal sealed unsafe class CpuCollector
{
    // shortcut: processor group 0 only (64 threads), use the Ex calls if a bigger PC matters
    private const int MaxCores = 64;

    [StructLayout(LayoutKind.Sequential)]
    private struct Times // SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION
    {
        public long Idle, Kernel, User, Dpc, Interrupt;
        public uint Interrupts;
    }

    private readonly Pdh.Counter _performance, _frequency, _queue;
    private readonly string? _name = Hardware.Cpu();
    private readonly Clock _clock = new();
    private readonly bool[] _isEfficiency = new bool[MaxCores];
    private readonly bool _hybrid;
    private readonly Times[] _previous = new Times[MaxCores];
    /// <summary>0 when unknown.</summary>
    private readonly double[] _mhz = new double[MaxCores];
    private int _previousCount;
    private double _queueLength;
    private double _load1, _load5, _load15;
    private bool _loadStarted;
    private ProcessStat[] _top = [];

    public CpuCollector(Pdh pdh)
    {
        _performance = pdh.Add(@"\Processor Information(*)\% Processor Performance");
        _frequency = pdh.Add(@"\Processor Information(*)\Processor Frequency");
        _queue = pdh.Add(@"\System\Processor Queue Length");
        _hybrid = ReadKinds();
    }

    /// <summary>True when the processor has two kinds of cores.</summary>
    private bool ReadKinds()
    {
        uint length = 0;
        _ = Native.GetLogicalProcessorInformationEx(0, null, &length); // RelationProcessorCore
        if (length == 0) return false;
        var buffer = new byte[length];
        fixed (byte* b = buffer)
        {
            if (Native.GetLogicalProcessorInformationEx(0, b, &length) == 0) return false;
            int lowest = 255, highest = 0;
            for (byte* p = b; p < b + length; p += *(int*)(p + 4))
                if (*(ushort*)(p + 40) == 0) (lowest, highest) = (Math.Min(lowest, p[9]), Math.Max(highest, p[9])); // group, efficiency class
            for (byte* p = b; p < b + length; p += *(int*)(p + 4))
                for (int i = 0; i < MaxCores && *(ushort*)(p + 40) == 0; i++)
                    if ((*(ulong*)(p + 32) >> i & 1) != 0) _isEfficiency[i] = highest != lowest && p[9] == lowest;
            return highest > lowest;
        }
    }

    private void ReadFrequencies()
    {
        Array.Clear(_mhz);
        // Instances are "group,number"; totals end with "_Total".
        foreach (ref readonly var item in _performance.Read())
            if (item.IsValid && Core(item.Instance) is >= 0 and var i) _mhz[i] = -item.Value;
        foreach (ref readonly var item in _frequency.Read())
            if (item.IsValid && Core(item.Instance) is >= 0 and var i && _mhz[i] < 0) _mhz[i] = item.Value * -_mhz[i] / 100;
        foreach (ref double mhz in _mhz.AsSpan()) mhz = Math.Max(0, mhz);

        static int Core(ReadOnlySpan<char> name) =>
            name.StartsWith("0,") && int.TryParse(name[2..], out int i) && i is >= 0 and < MaxCores ? i : -1;
    }

    public CpuStats Sample(ProcessTable processes, bool details)
    {
        var times = stackalloc Times[MaxCores];
        int length;
        int status = Native.NtQuerySystemInformation(8, times, MaxCores * sizeof(Times), &length);
        if (status != 0) throw new InvalidOperationException($"NtQuerySystemInformation 0x{status:X8}");
        int count = length / sizeof(Times);
        bool hasPrevious = _previousCount == count;
        _previousCount = count;

        if (details)
        {
            ReadFrequencies();
            _queueLength = _queue.First() ?? 0;
            _top = processes.Top(8, p => p.Cpu);
        }

        var cores = new CoreLoad[count];
        int efficiencies = 0;
        for (int i = 0; i < count; i++) efficiencies += _isEfficiency[i] ? 1 : 0;
        long allKernel = 0, allUser = 0, allIdle = 0;
        double frequencies = 0, efficiencyLoad = 0, efficiencyMhz = 0, performanceLoad = 0, performanceMhz = 0;
        int known = 0, nextEfficiency = 0, nextPerformance = efficiencies;
        for (int i = 0; i < count; i++)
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
            _previous[i] = times[i];
            if (_mhz[i] > 0)
            {
                known++;
                frequencies += _mhz[i];
            }
            if (_isEfficiency[i])
            {
                cores[nextEfficiency++] = new CoreLoad(load, true);
                efficiencyLoad += load;
                efficiencyMhz += _mhz[i];
            }
            else
            {
                cores[nextPerformance++] = new CoreLoad(load, false);
                performanceLoad += load;
                performanceMhz += _mhz[i];
            }
        }

        double span = allKernel + allUser;
        double system = span > 0 ? Math.Clamp(100 * (allKernel - allIdle) / span, 0, 100) : 0;
        double userPercent = span > 0 ? Math.Clamp(100 * allUser / span, 0, 100) : 0;
        double total = Math.Min(100, system + userPercent);

        if (hasPrevious)
        {
            double sample = total / 100 * count + _queueLength;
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

        int performances = count - efficiencies;
        return new CpuStats
        {
            Name = _name,
            Total = total,
            System = system,
            User = userPercent,
            Uptime = TimeSpan.FromMilliseconds(Environment.TickCount64),
            Cores = cores,
            FrequencyMHz = known > 0 ? frequencies / known : 0,
            Efficiency = _hybrid && efficiencies > 0 ? new CoreGroup(efficiencyLoad / efficiencies, efficiencyMhz / efficiencies) : null,
            Performance = _hybrid && performances > 0 ? new CoreGroup(performanceLoad / performances, performanceMhz / performances) : null,
            Load1 = _load1,
            Load5 = _load5,
            Load15 = _load15,
            Top = _top,
        };
    }

    /// <summary>The same loads, with the programs and frequencies of now.</summary>
    public CpuStats Refresh(CpuStats last, ProcessTable processes)
    {
        ReadFrequencies();
        double all = 0, efficiency = 0, performance = 0;
        int known = 0, efficiencies = 0;
        for (int i = 0; i < _previousCount; i++)
        {
            all += _mhz[i];
            if (_mhz[i] > 0) known++;
            if (_isEfficiency[i]) efficiency += _mhz[i];
            else performance += _mhz[i];
            if (_isEfficiency[i]) efficiencies++;
        }
        return last with
        {
            Top = _top = processes.Top(8, p => p.Cpu),
            FrequencyMHz = known > 0 ? all / known : 0,
            Efficiency = last.Efficiency is { } e ? e with { FrequencyMHz = efficiency / efficiencies } : null,
            Performance = last.Performance is { } p ? p with { FrequencyMHz = performance / (_previousCount - efficiencies) } : null,
        };
    }

    private static double Average(double previous, double sample, double seconds, double period)
    {
        double factor = Math.Exp(-seconds / period);
        return previous * factor + sample * (1 - factor);
    }
}

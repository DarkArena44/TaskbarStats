using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using TaskbarStats.Metrics;

namespace TaskbarStats.Mac;

/// <summary>What macOS measures. Used from one thread at a time. The parts named Top are left empty.</summary>
internal sealed unsafe class Machine
{
    // ---- processor ----

    private static readonly uint _host = Native.mach_host_self();
    private readonly string? _cpuName = Hardware.Clean(Encoding.UTF8.GetString(Native.Sysctl("machdep.cpu.brand_string")));
    private readonly bool[] _efficient = EfficientCores();
    private readonly DateTime _started = DateTime.UnixEpoch.AddSeconds(Native.SysctlNumber("kern.boottime"));
    private readonly Slow<Frequencies> _frequencies = new(TimeSpan.FromDays(1000), () => Probes.Ask("frequency") is null ? null : Frequencies.Open(), giveUp: true);
    private uint[] _ticks = [], _now = [];
    private (double Efficiency, double Performance, double All)? _speed;

    private static bool[] EfficientCores()
    {
        var kinds = new SortedDictionary<int, bool>();
        foreach (uint device in Native.Services("IOPlatformDevice"))
        {
            // "cpu0"
            string name = Native.Name(device);
            if (name.StartsWith("cpu", StringComparison.Ordinal) && int.TryParse(name.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out int core))
                kinds[core] = Native.Property(device, "cluster-type", Native.Text) == "E";
            Native.IOObjectRelease(device);
        }
        if (kinds.ContainsValue(true)) return [.. kinds.Values];
        // Without that list: the efficient cores come first.
        return [.. Enumerable.Repeat(true, (int)Native.SysctlNumber("hw.perflevel1.logicalcpu"))];
    }

    public CpuStats Cpu(bool details)
    {
        if (Native.host_processor_info(_host, 2 /* load */, out uint count, out int* info, out uint size) != 0) throw new InvalidOperationException("host_processor_info");
        if (_now.Length != size) _now = new uint[size];
        var ticks = _now; // user, system, idle, nice of each core
        new ReadOnlySpan<uint>(info, (int)size).CopyTo(ticks);
        Native.vm_deallocate(Native.Task, (nint)info, (nint)size * 4);

        double user = 0, system = 0, all = 0, efficient = 0, performant = 0;
        int slow = 0;
        for (int i = 0; i < count; i++)
            if (i < _efficient.Length && _efficient[i]) slow++;
        var cores = new CoreLoad[count];
        int nextSlow = 0, nextFast = slow; // the efficient ones first
        for (int i = 0; i < count; i++)
        {
            // Subtracted as unsigned numbers, so a counter may start again from zero.
            double Since(int state) => _ticks.Length == ticks.Length ? ticks[i * 4 + state] - _ticks[i * 4 + state] : 0;
            double u = Since(0) + Since(3), s = Since(1), idle = Since(2);
            user += u;
            system += s;
            all += u + s + idle;
            bool isSlow = i < _efficient.Length && _efficient[i];
            double busy = u + s + idle > 0 ? 100 * (u + s) / (u + s + idle) : 0;
            if (isSlow) efficient += busy;
            else performant += busy;
            cores[isSlow ? nextSlow++ : nextFast++] = new CoreLoad(busy, isSlow);
        }
        (_ticks, _now) = (ticks, _ticks);

        if (details) _speed = _frequencies.Value?.Read();
        bool mixed = slow > 0 && slow < count;
        return new CpuStats
        {
            Name = _cpuName,
            User = all > 0 ? 100 * user / all : 0,
            System = all > 0 ? 100 * system / all : 0,
            Total = all > 0 ? 100 * (user + system) / all : 0,
            Uptime = DateTime.UtcNow - _started,
            Cores = cores,
            FrequencyMHz = _speed?.All ?? Native.SysctlNumber("hw.cpufrequency") / 1e6, // the second one only exists on Intel
            Efficiency = mixed ? new CoreGroup(efficient / slow, _speed?.Efficiency ?? 0) : null,
            Performance = mixed ? new CoreGroup(performant / (count - slow), _speed?.Performance ?? 0) : null,
        };
    }

    /// <summary>The frequencies of this instant.</summary>
    public CpuStats Refresh(CpuStats last)
    {
        if (_frequencies.Value?.Read() is not { } speed) return last;
        _speed = speed;
        return last with
        {
            FrequencyMHz = speed.All,
            Efficiency = last.Efficiency is { } e ? e with { FrequencyMHz = speed.Efficiency } : null,
            Performance = last.Performance is { } p ? p with { FrequencyMHz = speed.Performance } : null,
        };
    }

    // ---- memory ----

    private readonly double _memory = Native.SysctlNumber("hw.memsize");
    private readonly Slow<string> _ramKind = new(TimeSpan.FromDays(1000), RamKind);

    private static string RamKind()
    {
        string answer = Tool.Run("/usr/sbin/system_profiler", "SPMemoryDataType", "-json");
        string type = Value("dimm_type"), speed = Value("dimm_speed");
        // "LPDDR5", "2667 MHz"
        if (!type.Contains("DDR", StringComparison.Ordinal) || type.Contains(' ')) type = "";
        speed = speed.EndsWith(" MHz", StringComparison.Ordinal) && int.TryParse(speed.AsSpan(0, speed.Length - 4), NumberStyles.None, CultureInfo.InvariantCulture, out _) ? speed[..^4] : "";

        // The first text of that name.
        string Value(string name)
        {
            int at = answer.IndexOf($"\"{name}\"", StringComparison.Ordinal);
            int start = at < 0 ? -1 : answer.IndexOf('"', at + name.Length + 2), end = start < 0 ? -1 : answer.IndexOf('"', start + 1);
            return end < 0 ? "" : answer[(start + 1)..end];
        }

        return (type != "" ? " " + type : "") + (speed != "" ? $" {speed} MHz" : "");
    }

    public static (double Used, double Wired, double Compressed) Memory()
    {
        uint count = 38;
        byte* vm = stackalloc byte[152 + 104];
        if (Native.host_statistics64(_host, 4, vm, ref count) != 0) throw new InvalidOperationException("host_statistics64");
        double Pages(int offset) => (double)*(uint*)(vm + offset) * Environment.SystemPageSize;
        double active = Pages(4), inactive = Pages(8), wired = Pages(12), purgeable = Pages(88), speculative = Pages(92), compressed = Pages(128), files = Pages(136);
        double used = Math.Clamp(active + inactive + speculative + wired + compressed - purgeable - files, wired + compressed, Native.SysctlNumber("hw.memsize"));
        return (used, wired, compressed);
    }

    public RamStats Ram()
    {
        var (used, wired, compressed) = Memory();
        var swap = Native.Sysctl("vm.swapusage"); // total, available, used
        return new RamStats
        {
            Name = $"{_memory / (1L << 30):0} Go{_ramKind.Value}",
            Used = used,
            Free = _memory - used,
            Wired = wired,
            Compressed = compressed,
            App = used - wired - compressed,
            Swap = swap.Length >= 24 ? BitConverter.ToUInt64(swap, 16) : 0,
            PressurePercent = Math.Clamp(100 - Native.SysctlNumber("kern.memorystatus_level"), 0, 100),
            Pressure = Native.SysctlNumber("kern.memorystatus_vm_pressure_level") switch { 4 => MemoryPressure.Critical, 2 => MemoryPressure.Warning, _ => MemoryPressure.Normal },
        };
    }

    // ---- disk ----

    private readonly Clock _diskClock = new();
    private (double Read, double Written) _bytes;
    private string? _drive;
    private readonly Slow<double[]> _smart = new(TimeSpan.FromMinutes(1), () => Probes.Ask("smart"), giveUp: true);
    private readonly Kept _drivers = new("IOBlockStorageDriver");
    private double _freeBefore;
    private readonly Slow<string> _freeSpace = new(TimeSpan.FromMinutes(1), () => Cocoa.FreeSpace().ToString("0", CultureInfo.InvariantCulture));

    public DiskStats Disk(bool watched)
    {
        // The drive with the most traffic since the start is the one of the system.
        (double Read, double Written) now = default;
        foreach (uint driver in _drivers.Services)
        {
            var bytes = Native.Property(driver, "Statistics", s =>
            {
                if (s == 0) _drivers.Forget();
                return (Read: Native.Number(s, "Bytes (Read)") ?? 0, Written: Native.Number(s, "Bytes (Write)") ?? 0);
            });
            if (bytes.Read + bytes.Written > now.Read + now.Written)
            {
                now = bytes;
                _drive ??= Hardware.Clean(Native.Property(driver, "Device Characteristics", d => d == 0 ? null : Native.Text(Native.CFDictionaryGetValue(d, Native.Key("Product Name"))), parents: true));
            }
        }
        double seconds = _diskClock.Lap();
        var before = _bytes;
        _bytes = now;
        var space = new DriveInfo("/");
        // Asking what can be made free is slow: sooner when something has changed.
        double available = space.AvailableFreeSpace;
        bool changed = Math.Abs(available - _freeBefore) > 50e6;
        if (changed) _freeBefore = available;
        if (changed || watched) _freeSpace.Hurry(10_000);
        double free = double.TryParse(_freeSpace.Value, CultureInfo.InvariantCulture, out double f) && f > 0 ? f : available;
        var smart = _smart.Value;
        return new DiskStats
        {
            Name = _drive,
            Free = free,
            Used = Math.Max(0, space.TotalSize - free),
            ReadRate = seconds > 0 ? Math.Max(0, now.Read - before.Read) / seconds : 0,
            WriteRate = seconds > 0 ? Math.Max(0, now.Written - before.Written) / seconds : 0,
            TotalRead = smart?[0],
            TotalWritten = smart?[1],
            TemperatureC = smart?[2],
            HealthPercent = smart?[3],
        };
    }

    // ---- graphics ----

    private readonly Dictionary<ulong, string?> _cards = [];
    private readonly Kept _accelerators = new("IOAccelerator");
    private readonly Clock _gpuClock = new();
    private Dictionary<int, double> _gpuTimes = [];
    private double _refreshRate;
    private long _refreshRateRead;

    public GpuStats Gpu()
    {
        string? name = null;
        double use = 0, memory = 0;
        bool found = false;
        foreach (uint card in _accelerators.Services)
        {
            (double Use, double Memory) now = Native.Property(card, "PerformanceStatistics", s =>
            {
                if (s == 0) _accelerators.Forget();
                return (Native.Number(s, "Device Utilization %") ?? Native.Number(s, "GPU Activity(%)") ?? 0, Native.Number(s, "In use system memory") ?? Native.Number(s, "vramUsedBytes") ?? 0);
            });
            // A Mac with two cards shows the one that works.
            if (!found || name is null || now.Use > use)
            {
                (use, memory) = now;
                name = NameOf(card);
                found = true;
            }
        }
        if (_refreshRateRead == 0 || Stopwatch.GetElapsedTime(_refreshRateRead).TotalSeconds > 4.5)
        {
            _refreshRateRead = Stopwatch.GetTimestamp();
            _refreshRate = Native.RefreshRate();
        }
        return new GpuStats
        {
            Name = name,
            Load = Math.Min(100, use),
            VideoDecodeLoad = null, // macOS does not tell
            MemoryUsed = memory,
            MemoryPercent = Math.Min(100, 100 * memory / _memory), // shared with the processor
            RefreshRate = _refreshRate,
        };
    }

    private string? NameOf(uint card)
    {
        ulong id;
        if (Native.IORegistryEntryGetRegistryEntryID(card, &id) == 0 && _cards.TryGetValue(id, out string? name)) return name;
        name = Hardware.Clean(Native.Property(card, "model", Native.Text, parents: true));
        double? cores = Native.Property(card, "gpu-core-count", v => v == 0 ? null : Native.NumberOf(v));
        if (name is not null && cores is not null) name += $", {cores} cœurs";
        return _cards[id] = name;
    }

    /// <summary>The load of each process since the previous call, by identifier.</summary>
    public Dictionary<int, double> GpuLoads()
    {
        double seconds = _gpuClock.Lap();
        var load = new Dictionary<int, double>();
        var times = new Dictionary<int, double>();
        foreach (uint card in Native.Services("IOAccelerator"))
        {
            foreach (uint client in Native.Children(card))
            {
                // "pid 812, WindowServer"
                string creator = Native.Property(client, "IOUserClientCreator", Native.Text) ?? "";
                int end = creator.IndexOf(',');
                if (creator.StartsWith("pid ", StringComparison.Ordinal) && int.TryParse(creator.AsSpan(4, (end < 0 ? creator.Length : end) - 4), NumberStyles.None, CultureInfo.InvariantCulture, out int pid))
                {
                    double busy = Native.Property(client, "AppUsage", apps =>
                    {
                        double sum = 0;
                        for (nint i = 0; apps != 0 && i < Native.CFArrayGetCount(apps); i++) sum += Native.Number(Native.CFArrayGetValueAtIndex(apps, i), "accumulatedGPUTime") ?? 0;
                        return sum;
                    });
                    times[pid] = times.GetValueOrDefault(pid) + busy;
                }
                Native.IOObjectRelease(client);
            }
            Native.IOObjectRelease(card);
        }
        if (seconds > 0)
            foreach (var (pid, busy) in times)
                if (_gpuTimes.TryGetValue(pid, out double before)) load[pid] = Math.Clamp((busy - before) / 1e9 / seconds * 100, 0, 100);
        _gpuTimes = times;
        return load;
    }
}

/// <summary>Services of the hardware registry, looked up again now and then, or once one is gone.</summary>
internal sealed class Kept(string name)
{
    private List<uint> _services = [];
    private long _next;

    public List<uint> Services
    {
        get
        {
            if (Environment.TickCount64 < _next) return _services;
            foreach (uint service in _services) Native.IOObjectRelease(service);
            _services = Native.Services(name);
            _next = Environment.TickCount64 + 30_000;
            return _services;
        }
    }

    public void Forget() => _next = 0;
}

/// <summary>A value that is slow to read, refreshed in the background. "giveUp": when there is none, do not look again.</summary>
internal sealed class Slow<T>(TimeSpan period, Func<T?> read, bool giveUp = false) where T : class
{
    private long _next, _read;
    private int _busy;
    private volatile T? _value;

    /// <summary>The next reading comes this long after the last one, in milliseconds.</summary>
    public void Hurry(long wait)
    {
        if (_busy == 0) _next = Math.Min(_next, _read + wait);
    }

    public T? Value
    {
        get
        {
            if (Environment.TickCount64 >= _next && Interlocked.Exchange(ref _busy, 1) == 0)
                Background.Run(() =>
                {
                    try { _value = read(); }
                    catch (Exception e) { Trace.WriteLine(e); }
                    _read = Environment.TickCount64;
                    _next = giveUp && _value is null ? long.MaxValue : Environment.TickCount64 + (long)period.TotalMilliseconds;
                    _busy = 0;
                });
            return _value;
        }
    }
}

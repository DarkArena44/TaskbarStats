using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TaskbarStats.Metrics;

namespace TaskbarStats.Mac;

internal sealed unsafe class MacMachine : Machine
{
    private static double Parse(string text) =>
        double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : 0;

    // ---- processes ----

    private readonly double _nanoseconds = Timebase();
    private Dictionary<(int, long), (double Cpu, double Read, double Write)> _previous = [];
    private readonly Dictionary<int, string?> _paths = [];
    private readonly Clock _othersClock = new();
    private long _nextOthers;
    private Dictionary<int, (double Cpu, double Memory, double Seconds, string Name)> _others = [];

    private static double Timebase()
    {
        uint* t = stackalloc uint[2];
        Native.mach_timebase_info(t);
        return (double)t[0] / t[1];
    }

    public override List<Proc> Processes(double seconds)
    {
        var pids = new int[4096];
        int count;
        fixed (int* p = pids) count = Native.proc_listallpids(p, pids.Length * sizeof(int));
        // macOS only lets a program measure the processes of its user. The tool "ps" may see the others, but is slower.
        if (Environment.TickCount64 >= _nextOthers)
        {
            _nextOthers = Environment.TickCount64 + 5_000;
            ReadOthers();
        }

        var list = new List<Proc>(count);
        var next = new Dictionary<(int, long), (double, double, double)>(count);
        byte* usage = stackalloc byte[256];
        foreach (int pid in pids.AsSpan(0, Math.Max(0, count)))
        {
            if (pid == 0) continue;
            bool mine = Native.proc_pid_rusage(pid, 2, usage) == 0;
            if (!mine && !_others.ContainsKey(pid)) continue;
            long created = mine ? *(long*)(usage + 80) : 0;
            var process = new Proc { Pid = pid, Created = created, Name = Path.GetFileName(PathOf(pid)) ?? "" };
            if (process.Name == "") process.Name = _others.TryGetValue(pid, out var other) ? other.Name : pid.ToString();
            if (mine)
            {
                var now = (Cpu: (*(ulong*)(usage + 16) + *(ulong*)(usage + 24)) * _nanoseconds, Read: (double)*(ulong*)(usage + 144), Write: (double)*(ulong*)(usage + 152));
                process.PrivateBytes = *(ulong*)(usage + 72); // the "memory" of Activity Monitor
                if (seconds > 0 && _previous.TryGetValue((pid, created), out var before))
                {
                    process.Cpu = Math.Max(0, now.Cpu - before.Cpu) / 1e9 / seconds * 100;
                    process.ReadRate = Math.Max(0, now.Read - before.Read) / seconds;
                    process.WriteRate = Math.Max(0, now.Write - before.Write) / seconds;
                }
                next[(pid, created)] = now;
            }
            else (process.Cpu, process.PrivateBytes, _, _) = _others[pid];
            list.Add(process);
        }
        _previous = next;
        if (_paths.Count > 2 * count + 100) _paths.Clear();
        return list;
    }

    private void ReadOthers()
    {
        double seconds = _othersClock.Lap();
        var next = new Dictionary<int, (double, double, double, string)>();
        // "  123  45678  12:34.56 launchd"
        foreach (string line in Run("/bin/ps", "-Axo", "pid=,rss=,time=,ucomm=").Split('\n'))
        {
            var words = line.Split(' ', 4, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 4) continue;
            int pid = int.Parse(words[0]);
            double time = 0;
            foreach (string part in words[2].Split(':', '-')) time = time * 60 + Parse(part);
            double load = seconds > 0 && _others.TryGetValue(pid, out var before) ? Math.Max(0, time - before.Seconds) / seconds * 100 : 0;
            next[pid] = (load, Parse(words[1]) * 1024, time, words[3].Trim());
        }
        _others = next;
    }

    public override string? PathOf(int pid)
    {
        if (_paths.TryGetValue(pid, out string? path)) return path;
        byte* text = stackalloc byte[4096];
        int length = Native.proc_pidpath(pid, text, 4096);
        return _paths[pid] = length > 0 ? Encoding.UTF8.GetString(text, length) : null;
    }

    // ---- processor ----

    private readonly uint _host = Native.mach_host_self();
    private readonly string? _cpuName = Hardware.Clean(Encoding.UTF8.GetString(Native.Sysctl("machdep.cpu.brand_string")));
    private readonly bool[] _efficient = EfficientCores();
    private readonly DateTime _started = DateTime.UnixEpoch.AddSeconds(Native.SysctlNumber("kern.boottime"));
    private readonly Slow<Frequencies> _frequencies = new(TimeSpan.FromDays(1000), () => Probes.Ask("frequency") is null ? null! : Frequencies.Open()!, giveUp: true);
    private uint[] _ticks = [];

    private static bool[] EfficientCores()
    {
        var kinds = new SortedDictionary<int, bool>();
        foreach (uint device in Native.Services("IOPlatformDevice"))
        {
            if (Regex.Match(Native.Name(device), @"^cpu(\d+)$") is { Success: true } m)
                kinds[int.Parse(m.Groups[1].Value)] = Native.Property(device, "cluster-type", Native.Text) == "E";
            Native.IOObjectRelease(device);
        }
        if (kinds.ContainsValue(true)) return [.. kinds.Values];
        // Without that list: the efficient cores come first.
        return [.. Enumerable.Repeat(true, (int)Native.SysctlNumber("hw.perflevel1.logicalcpu"))];
    }

    public override CpuStats Cpu()
    {
        if (Native.host_processor_info(_host, 2 /* load */, out uint count, out int* info, out uint size) != 0) throw new InvalidOperationException("host_processor_info");
        var ticks = new ReadOnlySpan<uint>(info, (int)size).ToArray(); // user, system, idle, nice of each core
        Native.vm_deallocate(Native.Task, (nint)info, (nint)size * 4);

        double user = 0, system = 0, all = 0;
        var cores = new CoreLoad[count];
        for (int i = 0; i < count; i++)
        {
            // Subtracted as unsigned numbers, so a counter may start again from zero.
            double Since(int state) => _ticks.Length == ticks.Length ? ticks[i * 4 + state] - _ticks[i * 4 + state] : 0;
            double u = Since(0) + Since(3), s = Since(1), idle = Since(2);
            user += u;
            system += s;
            all += u + s + idle;
            cores[i] = new CoreLoad(u + s + idle > 0 ? 100 * (u + s) / (u + s + idle) : 0, i < _efficient.Length && _efficient[i]);
        }
        _ticks = ticks;

        var speed = _frequencies.Value?.Read();
        bool mixed = cores.Any(c => c.IsEfficiency) && !cores.All(c => c.IsEfficiency);
        CoreGroup? Group(bool efficient, double mhz) => mixed ? new CoreGroup(cores.Where(c => c.IsEfficiency == efficient).Average(c => c.Load), mhz) : null;
        double* load = stackalloc double[3];
        Native.getloadavg(load, 3);
        return new CpuStats
        {
            Name = _cpuName,
            User = all > 0 ? 100 * user / all : 0,
            System = all > 0 ? 100 * system / all : 0,
            Total = all > 0 ? 100 * (user + system) / all : 0,
            Uptime = DateTime.UtcNow - _started,
            Cores = cores.OrderByDescending(c => c.IsEfficiency).ToArray(),
            FrequencyMHz = speed?.All ?? Native.SysctlNumber("hw.cpufrequency") / 1e6, // the second one only exists on Intel
            Efficiency = Group(true, speed?.Efficiency ?? 0),
            Performance = Group(false, speed?.Performance ?? 0),
            Load1 = load[0],
            Load5 = load[1],
            Load15 = load[2],
        };
    }

    // ---- memory ----

    private readonly double _memory = Native.SysctlNumber("hw.memsize");
    private readonly Slow<string> _ramKind = new(TimeSpan.FromDays(1000), RamKind);

    private static string RamKind()
    {
        string answer = Run("/usr/sbin/system_profiler", "SPMemoryDataType", "-json");
        string type = Regex.Match(answer, @"""dimm_type""\s*:\s*""(\w*DDR\w*)""").Groups[1].Value;
        string speed = Regex.Match(answer, @"""dimm_speed""\s*:\s*""(\d+) MHz""").Groups[1].Value;
        return (type != "" ? " " + type : "") + (speed != "" ? $" {speed} MHz" : "");
    }

    public override RamStats Ram()
    {
        uint count = 38;
        byte* vm = stackalloc byte[152 + 104];
        if (Native.host_statistics64(_host, 4, vm, ref count) != 0) throw new InvalidOperationException("host_statistics64");
        double Pages(int offset) => (double)*(uint*)(vm + offset) * Environment.SystemPageSize;
        double active = Pages(4), inactive = Pages(8), wired = Pages(12), purgeable = Pages(88), speculative = Pages(92), compressed = Pages(128), files = Pages(136);
        double used = Math.Clamp(active + inactive + speculative + wired + compressed - purgeable - files, wired + compressed, _memory);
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
    private readonly Slow<double[]> _smart = new(TimeSpan.FromMinutes(1), () => Probes.Ask("smart")!, giveUp: true);
    private readonly Slow<string> _freeSpace = new(TimeSpan.FromSeconds(10), () => $"{Cocoa.FreeSpace():0}");

    public override DiskStats Disk()
    {
        // The drive with the most traffic since the start is the one of the system.
        (double Read, double Written) now = default;
        foreach (uint driver in Native.Services("IOBlockStorageDriver"))
        {
            var bytes = Native.Property(driver, "Statistics", s => (Read: Native.Number(s, "Bytes (Read)") ?? 0, Written: Native.Number(s, "Bytes (Write)") ?? 0));
            if (bytes.Read + bytes.Written > now.Read + now.Written)
            {
                now = bytes;
                _drive ??= Hardware.Clean(Native.Property(driver, "Device Characteristics", d => d == 0 ? null : Native.Text(Native.CFDictionaryGetValue(d, Native.Key("Product Name"))), parents: true));
            }
            Native.IOObjectRelease(driver);
        }
        double seconds = _diskClock.Lap();
        var before = _bytes;
        _bytes = now;
        var space = new DriveInfo("/");
        double free = _freeSpace.Value is { } f && Parse(f) > 0 ? Parse(f) : space.AvailableFreeSpace;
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

    // ---- network ----

    /// <summary>"en0" is "Wi-Fi".</summary>
    private readonly Lazy<Dictionary<string, string>> _ports = new(() =>
        Regex.Matches(Run("/usr/sbin/networksetup", "-listallhardwareports"), @"Hardware Port: (.+)\nDevice: (\S+)")
            .DistinctBy(m => m.Groups[2].Value).ToDictionary(m => m.Groups[2].Value, m => m.Groups[1].Value));

    public override string? NetworkModel(NetworkInterface nic) => InterfaceName(nic);

    public override string InterfaceName(NetworkInterface nic) => _ports.Value.GetValueOrDefault(nic.Name, nic.Name.StartsWith("utun") ? "VPN" : nic.Name);

    public override bool IsWifi(NetworkInterface nic) => InterfaceName(nic) == "Wi-Fi";

    /// <summary>macOS keeps the name of the network for apps that ask for the location.</summary>
    public override string? Ssid(NetworkInterface nic) => null;

    private Dictionary<int, (long Down, long Up)> _traffic = [];

    public override Dictionary<int, (long Down, long Up)> Traffic()
    {
        var next = new Dictionary<int, (long Down, long Up)>();
        // "Google Chrome H.1234,5678,910,". Without "-n", it looks up the name of each address, for seconds.
        foreach (string line in Run("/usr/bin/nettop", "-P", "-x", "-n", "-L", "1", "-J", "bytes_in,bytes_out").Split('\n'))
        {
            var cells = line.Split(',');
            int dot = cells[0].LastIndexOf('.');
            if (cells.Length < 3 || dot < 0 || !int.TryParse(cells[0].AsSpan(dot + 1), out int pid) || !long.TryParse(cells[1], out long down) || !long.TryParse(cells[2], out long up)) continue;
            next[pid] = (down, up);
        }
        if (next.Count == 0) return [];
        var before = _traffic;
        _traffic = next;
        return next.ToDictionary(t => t.Key, t => (Math.Max(0, t.Value.Down - before.GetValueOrDefault(t.Key).Down), Math.Max(0, t.Value.Up - before.GetValueOrDefault(t.Key).Up)));
    }

    // ---- graphics ----

    private readonly Clock _gpuClock = new();
    private Dictionary<int, double> _gpuTimes = [];

    public override (GpuStats, Dictionary<int, double>) Gpu()
    {
        double seconds = _gpuClock.Lap();
        var load = new Dictionary<int, double>();
        var times = new Dictionary<int, double>();
        string? name = null;
        double use = 0, memory = 0;
        foreach (uint card in Native.Services("IOAccelerator"))
        {
            (double Use, double Memory) now = Native.Property(card, "PerformanceStatistics", s =>
                (Native.Number(s, "Device Utilization %") ?? Native.Number(s, "GPU Activity(%)") ?? 0, Native.Number(s, "In use system memory") ?? Native.Number(s, "vramUsedBytes") ?? 0));
            // A Mac with two cards shows the one that works.
            if (name is null || now.Use > use)
            {
                (use, memory) = now;
                name = Hardware.Clean(Native.Property(card, "model", Native.Text, parents: true));
                double? cores = Native.Property(card, "gpu-core-count", v => v == 0 ? null : Native.NumberOf(v));
                if (name is not null && cores is not null) name += $", {cores} cœurs";
            }
            foreach (uint client in Native.Children(card))
            {
                // "pid 812, WindowServer"
                string creator = Native.Property(client, "IOUserClientCreator", Native.Text) ?? "";
                if (Regex.Match(creator, @"^pid (\d+)") is { Success: true } m)
                {
                    int pid = int.Parse(m.Groups[1].Value);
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

        return (new GpuStats
        {
            Name = name,
            Load = Math.Min(100, use),
            VideoDecodeLoad = null, // macOS does not tell
            MemoryUsed = memory,
            MemoryPercent = Math.Min(100, 100 * memory / _memory), // shared with the processor
            RefreshRate = Native.RefreshRate(),
        }, load);
    }
}

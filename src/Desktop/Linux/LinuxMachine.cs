using System.Globalization;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TaskbarStats.Metrics;

namespace TaskbarStats.Linux;

internal sealed class LinuxMachine : Machine
{
    // ---- files of the kernel ----

    private readonly byte[] _buffer = new byte[1 << 16];

    /// <summary>For the many small files read each second. "" when missing or refused.</summary>
    private string Fast(string path)
    {
        try
        {
            using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Encoding.UTF8.GetString(_buffer, 0, RandomAccess.Read(file, _buffer, 0));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    internal static string Read(string path)
    {
        try { return File.ReadAllText(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    internal static double Number(string text) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;

    private static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    // ---- processes ----

    private const double Ticks = 100; // per second, the same on every usual kernel
    private Dictionary<(int, long), (double Cpu, double Read, double Write)> _previous = [];
    private readonly Dictionary<int, long> _refused = [];

    public override List<Proc> Processes(double seconds)
    {
        var list = new List<Proc>(_previous.Count + 16);
        var next = new Dictionary<(int, long), (double, double, double)>(_previous.Count + 16);
        foreach (string folder in Directory.EnumerateDirectories("/proc"))
        {
            if (!int.TryParse(folder.AsSpan(6), out int pid)) continue;
            string stat = Fast(folder + "/stat");
            int open = stat.IndexOf('('), close = stat.LastIndexOf(')');
            if (open < 0 || close < open) continue; // it has just ended
            var f = stat[(close + 2)..].Split(' ');
            if (f.Length < 22) continue;
            string name = stat[(open + 1)..close];
            long created = long.Parse(f[19]);
            var process = new Proc { Pid = pid, Created = created, Name = name };
            bool kernel = f[1] == "2" || pid == 2;
            double read = 0, written = 0;
            if (!kernel)
            {
                // The kernel cuts names at 15 letters.
                if (name.Length == 15 && LongName(pid, created, name) is { } full) process.Name = full;
                var memory = Fast(folder + "/statm").Split(' ');
                if (memory.Length > 2) process.PrivateBytes = Math.Max(0, Number(memory[1]) - Number(memory[2])) * Environment.SystemPageSize;
                // The files of other users are refused each time: ask once.
                if (_refused.GetValueOrDefault(pid) != created)
                {
                    string io = Fast(folder + "/io");
                    if (io == "") _refused[pid] = created;
                    read = Field(io, "read_bytes:");
                    written = Field(io, "\nwrite_bytes:");
                }
            }
            double cpu = Number(f[11]) + Number(f[12]);
            if (seconds > 0 && _previous.TryGetValue((pid, created), out var before))
            {
                process.Cpu = Math.Max(0, cpu - before.Cpu) / Ticks / seconds * 100;
                process.ReadRate = Math.Max(0, read - before.Read) / seconds;
                process.WriteRate = Math.Max(0, written - before.Write) / seconds;
            }
            next[(pid, created)] = (cpu, read, written);
            list.Add(process);
        }
        _previous = next;
        return list;
    }

    private readonly Dictionary<(int, long), string?> _names = [];

    private string? LongName(int pid, long created, string name)
    {
        if (_names.TryGetValue((pid, created), out string? full)) return full;
        if (_names.Count > 1000) _names.Clear();
        string file = Path.GetFileName(PathOf(pid) ?? "");
        return _names[(pid, created)] = file.StartsWith(name) ? file : null;
    }

    private static double Field(string text, string name)
    {
        int start = text.IndexOf(name, StringComparison.Ordinal);
        if (start < 0) return 0;
        start += name.Length;
        int end = text.IndexOf('\n', start);
        return Number(text[start..(end < 0 ? text.Length : end)].Replace("kB", ""));
    }

    public override string? PathOf(int pid)
    {
        try { return new FileInfo($"/proc/{pid}/exe").LinkTarget?.Replace(" (deleted)", ""); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // ---- processor ----

    private readonly string? _cpuName = Hardware.Clean(Regex.Match(Read("/proc/cpuinfo"), @"^model name\s*:\s*(.+)$", RegexOptions.Multiline) is { Success: true } m ? m.Groups[1].Value : null);
    // Only on Intel processors with two kinds of cores.
    private readonly HashSet<int> _efficient = Cpus(Read("/sys/devices/cpu_atom/cpus"));
    private Dictionary<int, (double User, double System, double Idle)> _times = [];

    /// <summary>"0-3,8" becomes 0, 1, 2, 3, 8.</summary>
    internal static HashSet<int> Cpus(string list)
    {
        var all = new HashSet<int>();
        foreach (string part in list.Trim().Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var ends = part.Split('-');
            for (int i = int.Parse(ends[0]); i <= int.Parse(ends[^1]); i++) all.Add(i);
        }
        return all;
    }

    public override CpuStats Cpu()
    {
        var times = new Dictionary<int, (double User, double System, double Idle)>();
        foreach (string line in Fast("/proc/stat").Split('\n'))
        {
            if (!line.StartsWith("cpu") || line.Length < 5 || !char.IsAsciiDigit(line[3])) continue;
            // cpu0 user nice system idle iowait irq softirq steal
            var v = Words(line);
            times[int.Parse(v[0].AsSpan(3))] = (Number(v[1]) + Number(v[2]),
                Number(v[3]) + v.Skip(6).Take(3).Sum(Number), Number(v[4]) + Number(v[5]));
        }

        double user = 0, system = 0, all = 0;
        var cores = new List<(CoreLoad Core, double Mhz)>();
        var frequencies = Frequencies(times.Keys);
        foreach (var (cpu, now) in times.OrderBy(t => t.Key))
        {
            double load = 0;
            if (_times.TryGetValue(cpu, out var before))
            {
                double u = Math.Max(0, now.User - before.User), s = Math.Max(0, now.System - before.System), i = Math.Max(0, now.Idle - before.Idle);
                user += u;
                system += s;
                all += u + s + i;
                if (u + s + i > 0) load = 100 * (u + s) / (u + s + i);
            }
            cores.Add((new CoreLoad(load, _efficient.Contains(cpu)), frequencies.GetValueOrDefault(cpu)));
        }
        _times = times;

        CoreGroup? Group(bool efficient)
        {
            var group = cores.Where(c => c.Core.IsEfficiency == efficient).ToList();
            return _efficient.Count == 0 || group.Count == 0 ? null : new CoreGroup(group.Average(c => c.Core.Load), group.Average(c => c.Mhz));
        }
        var load3 = Words(Fast("/proc/loadavg"));
        return new CpuStats
        {
            Name = _cpuName,
            User = all > 0 ? 100 * user / all : 0,
            System = all > 0 ? 100 * system / all : 0,
            Total = all > 0 ? 100 * (user + system) / all : 0,
            Uptime = TimeSpan.FromSeconds(Number(Words(Fast("/proc/uptime")).FirstOrDefault() ?? "")),
            Cores = cores.Select(c => c.Core).OrderByDescending(c => c.IsEfficiency).ToArray(),
            FrequencyMHz = cores.Select(c => c.Mhz).Where(m => m > 0).DefaultIfEmpty().Average(),
            Efficiency = Group(true),
            Performance = Group(false),
            Load1 = Number(load3.ElementAtOrDefault(0) ?? ""),
            Load5 = Number(load3.ElementAtOrDefault(1) ?? ""),
            Load15 = Number(load3.ElementAtOrDefault(2) ?? ""),
        };
    }

    private Dictionary<int, double> Frequencies(IEnumerable<int> cpus)
    {
        var found = new Dictionary<int, double>();
        foreach (int cpu in cpus)
        {
            string file = $"/sys/devices/system/cpu/cpu{cpu}/cpufreq/scaling_cur_freq";
            if (!File.Exists(file)) break;
            found[cpu] = Number(Fast(file)) / 1000;
        }
        if (found.Count > 0) return found;
        // Virtual machines have no cpufreq.
        int current = -1;
        foreach (string line in Read("/proc/cpuinfo").Split('\n'))
        {
            if (line.StartsWith("processor")) current = (int)Number(line[(line.IndexOf(':') + 1)..]);
            else if (line.StartsWith("cpu MHz")) found[current] = Number(line[(line.IndexOf(':') + 1)..]);
        }
        return found;
    }

    // ---- memory ----

    private string? _ramName;

    public override RamStats Ram()
    {
        string info = "\n" + Fast("/proc/meminfo");
        double Get(string name) => Field(info, $"\n{name}:") * 1024;
        double total = Get("MemTotal"), used = total - Get("MemAvailable");
        // Clamped so that App + Wired + Compressed is always Used.
        double wired = Math.Min(used, Get("SUnreclaim") + Get("KernelStack") + Get("PageTables") + Get("Percpu") + Get("Mlocked"));
        double compressed = Math.Min(used - wired, Get("Zswap") + Zram());
        double swapTotal = Get("SwapTotal"), swap = swapTotal - Get("SwapFree");

        // Share of the last ten seconds during which every process waited for memory.
        string pressure = Fast("/proc/pressure/memory");
        int full = pressure.IndexOf("full avg10=", StringComparison.Ordinal);
        double stalled = full < 0 ? 0 : Number(pressure[(full + 11)..].Split(' ')[0]);
        double percent = total > 0 ? 100 * (used + swap) / (total + swapTotal) : 0;
        return new RamStats
        {
            Name = _ramName ??= RamName(Read("/run/udev/data/+dmi:id"), total),
            Used = used,
            Free = total - used,
            Wired = wired,
            Compressed = compressed,
            App = used - wired - compressed,
            Swap = swap,
            PressurePercent = percent,
            Pressure = stalled >= 10 ? MemoryPressure.Critical : used >= 0.85 * total ? MemoryPressure.Warning : MemoryPressure.Normal,
        };
    }

    private double Zram()
    {
        double sum = 0;
        for (int i = 0; File.Exists($"/sys/block/zram{i}/mm_stat"); i++)
            sum += Number(Words(Fast($"/sys/block/zram{i}/mm_stat")).ElementAtOrDefault(2) ?? "");
        return sum;
    }

    /// <summary>The memory modules are in the hardware database of the system, or else only the size is known.</summary>
    internal static string RamName(string database, double total)
    {
        string Get(string key) => Regex.Match(database, $@"MEMORY_DEVICE_\d+_{key}=(.+)") is { Success: true } m ? m.Groups[1].Value.Trim() : "";
        double modules = Regex.Matches(database, @"MEMORY_DEVICE_\d+_SIZE=(\d+)").Sum(m => Number(m.Groups[1].Value));
        double size = modules / (1L << 30);
        if (size < 1)
        {
            // The kernel and the graphics card keep a part for themselves: 31.2 is 32.
            size = total / (1L << 30);
            double step = size > 32 ? 8 : size > 16 ? 4 : size > 8 ? 2 : 1;
            size = Math.Ceiling(size / step) * step;
        }
        string kind = Get("TYPE"), speed = Get("CONFIGURED_SPEED_MTS");
        if (!kind.Contains("DDR")) return $"{size:0} Go";
        return $"{size:0} Go {kind}{(speed != "" ? $" {speed} MHz" : "")}";
    }

    // ---- disk ----

    private readonly string? _drive = SystemDrive();
    private readonly string[] _counters = Counters(SystemDrive());
    private readonly Clock _diskClock = new();
    private (double Read, double Written) _sectors;
    private string? _temperature;
    private readonly Slow<double?[]> _smart = new(TimeSpan.FromMinutes(5), Smart);

    /// <summary>The physical drive that holds the system: "nvme0n1", "sda".</summary>
    private static string? SystemDrive()
    {
        // 36 35 98:0 /root / rw - ext4 /dev/sda2 rw
        var mount = Read("/proc/self/mountinfo").Split('\n').Select(l => l.Split(' ')).LastOrDefault(f => f.Length > 9 && f[4] == "/");
        if (mount is null) return null;
        string device = mount[Array.IndexOf(mount, "-") + 2];
        try { device = File.ResolveLinkTarget($"/sys/dev/block/{mount[2]}", true)?.Name ?? File.ResolveLinkTarget(device, true)?.Name ?? Path.GetFileName(device); }
        catch (IOException) { device = Path.GetFileName(device); }
        for (int i = 0; i < 5; i++) // encrypted and logical volumes are layers over a partition
        {
            string slaves = $"/sys/class/block/{device}/slaves";
            if (!Directory.Exists(slaves) || Directory.EnumerateFileSystemEntries(slaves).FirstOrDefault() is not { } below) break;
            device = Path.GetFileName(below);
        }
        if (File.Exists($"/sys/class/block/{device}/partition"))
            device = Path.GetFileName(Path.GetDirectoryName(File.ResolveLinkTarget($"/sys/class/block/{device}", true)!.FullName)!);
        return Directory.Exists($"/sys/block/{device}") ? device : null;
    }

    /// <summary>The names under which the kernel counts the traffic of a drive.</summary>
    private static string[] Counters(string? drive)
    {
        if (drive is null) return [];
        // An NVMe drive that several controllers may share can count under its paths only: "nvme0c0n1" for "nvme0n1".
        if (Regex.Match(drive, @"^(nvme\d+)(n\d+)$") is { Success: true } m && Words(Read($"/sys/block/{drive}/stat")).All(w => w == "0"))
        {
            var paths = Directory.EnumerateFileSystemEntries("/sys/block", $"{m.Groups[1].Value}c*{m.Groups[2].Value}").Select(p => Path.GetFileName(p)!).ToArray();
            if (paths.Length > 0) return paths;
        }
        return [drive];
    }

    public override DiskStats Disk()
    {
        var space = new DriveInfo("/");
        double read = 0, write = 0;
        if (_drive is not null)
        {
            var now = (Read: 0.0, Written: 0.0);
            foreach (string counted in _counters)
            {
                var stat = Words(Fast($"/sys/block/{counted}/stat"));
                now = (now.Read + Number(stat[2]) * 512, now.Written + Number(stat[6]) * 512);
            }
            double seconds = _diskClock.Lap();
            if (seconds > 0) (read, write) = (Math.Max(0, now.Read - _sectors.Read) / seconds, Math.Max(0, now.Written - _sectors.Written) / seconds);
            _sectors = now;
        }
        _temperature ??= Thermometer() ?? "";
        var smart = _smart.Value;
        return new DiskStats
        {
            Name = Hardware.Clean(Read($"/sys/block/{_drive}/device/model") is { Length: > 1 } model ? model : Read($"/sys/block/{_drive}/device/name")),
            Free = space.AvailableFreeSpace,
            Used = space.TotalSize - space.TotalFreeSpace,
            ReadRate = read,
            WriteRate = write,
            TemperatureC = _temperature != "" && Number(Fast(_temperature)) is > 0 and var t ? t / 1000 : null,
            TotalRead = smart?[0],
            TotalWritten = smart?[1],
            HealthPercent = smart?[2],
        };
    }

    private string? Thermometer()
    {
        string device = $"/sys/block/{_drive}/device";
        foreach (string folder in (string[])[device, device + "/hwmon"])
            if (Directory.Exists(folder))
                foreach (string sensor in Directory.EnumerateDirectories(folder, "hwmon*"))
                    if (File.Exists(sensor + "/temp1_input")) return sensor + "/temp1_input";
        return null;
    }

    /// <summary>Bytes read, bytes written, health. Asks the disk service of the desktop, which may read them without a password.</summary>
    private static double?[] Smart()
    {
        const string service = "org.freedesktop.UDisks2";
        double?[] nothing = [null, null, null];
        if (SystemDrive() is not { } drive || !drive.StartsWith("nvme")) return nothing;
        string path = Run("busctl", "--system", "--json=short", "get-property", service, $"/org/freedesktop/UDisks2/block_devices/{drive}", service + ".Block", "Drive");
        if (path == "") return nothing;
        path = JsonDocument.Parse(path).RootElement.GetProperty("data").GetString()!;
        string answer = Run("busctl", "--system", "--json=short", "call", service, path, service + ".NVMe.Controller", "SmartGetAttributes", "a{sv}", "0");
        if (answer == "") return nothing;
        var values = JsonDocument.Parse(answer).RootElement.GetProperty("data")[0];
        double? Get(string name) => values.TryGetProperty(name, out var v) ? v.GetProperty("data").GetDouble() : null;
        return [Get("total_data_read"), Get("total_data_written"), Get("percent_used") is { } worn ? Math.Max(0, 100 - worn) : null];
    }

    // ---- network ----

    public override string? NetworkModel(NetworkInterface nic) => PciName($"/sys/class/net/{nic.Name}/device") ?? (IsWifi(nic) ? "Wi-Fi" : nic.Name);

    public override string InterfaceName(NetworkInterface nic) => nic.Name;

    public override bool IsWifi(NetworkInterface nic) => Directory.Exists($"/sys/class/net/{nic.Name}/wireless");

    public override string? Ssid(NetworkInterface nic)
    {
        string name = Run("iwgetid", nic.Name, "--raw").Trim();
        if (name != "") return name;
        // GENERAL.CONNECTION is the profile, which has the name of the network.
        name = Run("nmcli", "--get-values", "GENERAL.CONNECTION", "device", "show", nic.Name).Trim();
        return name != "" ? name : null;
    }

    private static readonly Dictionary<string, string?> PciNames = [];

    /// <summary>The name of a card, from the list of known hardware that every distribution has.</summary>
    internal static string? PciName(string device)
    {
        lock (PciNames)
        {
            if (PciNames.TryGetValue(device, out string? known)) return known;
            string vendor = Read(device + "/vendor").Trim(), model = Read(device + "/device").Trim();
            string? found = null;
            if (vendor.Length == 6 && model.Length == 6)
                foreach (string file in (string[])["/usr/share/hwdata/pci.ids", "/usr/share/misc/pci.ids"])
                    if (File.Exists(file) && (found = FindPci(File.ReadLines(file), vendor[2..], model[2..])) is not null) break;
            return PciNames[device] = found;
        }
    }

    internal static string? FindPci(IEnumerable<string> lines, string vendor, string device)
    {
        string? brand = null;
        foreach (string line in lines)
        {
            if (brand is null)
            {
                if (line.StartsWith(vendor + "  ")) brand = line[6..];
            }
            else if (line.StartsWith($"\t{device}  ")) return Shorten(brand, line[7..]);
            else if (line.Length > 0 && line[0] != '\t' && line[0] != '#') return null;
        }
        return null;
    }

    /// <summary>"Navi 22 [Radeon RX 6700 XT]" of "Advanced Micro Devices, Inc. [AMD/ATI]" is "AMD Radeon RX 6700 XT".</summary>
    private static string? Shorten(string brand, string model)
    {
        brand = brand.Contains("AMD") ? "AMD" : brand.Split(' ', ',')[0] is "NVIDIA" ? "NVIDIA" : brand.Split(' ', ',')[0];
        if (Regex.Match(model, @"\[([^\]]+)\]") is { Success: true } inside && brand is "AMD" or "NVIDIA" or "Intel") model = inside.Groups[1].Value;
        model = Regex.Replace(model, @"^RTL\S+ | PCI Express\b| PCIe\b| \([^)]*\)|/.*$", " ").Trim();
        return Hardware.Clean($"{brand} {model}");
    }

    private Dictionary<string, (long Down, long Up)> _sockets = [];

    public override Dictionary<int, (long Down, long Up)> Traffic()
    {
        var next = new Dictionary<string, (long, long)>();
        var traffic = new Dictionary<int, (long Down, long Up)>();
        foreach (string line in Run("ss", "-tinpHO").Split('\n'))
        {
            var words = Words(line);
            int user = line.IndexOf("pid=", StringComparison.Ordinal);
            if (words.Length < 6 || user < 0) continue;
            long Get(string name) => Array.Find(words, w => w.StartsWith(name)) is { } w && long.TryParse(w.AsSpan(name.Length), out long v) ? v : 0;
            var now = (Down: Get("bytes_received:"), Up: Get("bytes_acked:"));
            string key = words[3] + words[4];
            next[key] = now;
            int pid = int.Parse(line.AsSpan(user + 4, line.IndexOfAny([',', ')'], user) - user - 4));
            var before = _sockets.GetValueOrDefault(key);
            var total = traffic.GetValueOrDefault(pid);
            traffic[pid] = (total.Down + Math.Max(0, now.Down - before.Down), total.Up + Math.Max(0, now.Up - before.Up));
        }
        _sockets = next;
        return traffic;
    }

    // ---- graphics ----

    private readonly LinuxGpu _gpu = new();

    public override (GpuStats, Dictionary<int, double>) Gpu() => _gpu.Sample();
}

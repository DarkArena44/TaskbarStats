using System.IO;
using TaskbarStats.UI;

namespace TaskbarStats;

/// <summary>Sample numbers for the pictures of the README, with documentation-only public addresses.</summary>
static class Samples
{
    /// <summary>The app was started with "--demo": it shows these numbers instead of those of the computer.</summary>
    public static bool Demo;

    const double Ko = 1e3, Mo = 1024 * 1024, Go = 1024 * Mo;

    public static readonly Snapshot Data = OperatingSystem.IsMacOS() ? Mac() : Windows();

    static Snapshot Windows() => new(
        new CpuStats
        {
            Name = "AMD Ryzen 7 7800X3D", Total = 18, System = 5, User = 13, Uptime = new TimeSpan(2, 6, 14, 0), FrequencyMHz = 4823,
            Cores = [.. new double[] { 46, 22, 31, 12, 27, 9, 18, 6, 35, 14, 21, 8, 16, 5, 11, 7 }.Select(load => new CoreLoad(load, false))],
            Load1 = 2.94, Load5 = 2.41, Load15 = 1.87,
            Top = [P("chrome", 41.2), P("dwm", 18.6), P("explorer", 9.4), P("firefox", 7.1), P("Taskmgr", 3.8), P("svchost", 2.2), P("notepad", 1.1), P("TaskbarStats", 0.6)],
        },
        new RamStats
        {
            Name = "32 Go DDR5 6000 MHz", App = 9.62 * Go, Wired = 3.18 * Go, Compressed = 1.46 * Go, Used = 14.26 * Go, Free = 16.88 * Go, Swap = 0.42 * Go,
            PressurePercent = 46, Pressure = MemoryPressure.Normal,
            Top = [P("chrome", 1384 * Mo), P("firefox", 912 * Mo), P("chrome", 641 * Mo), P("explorer", 318 * Mo), P("dwm", 276 * Mo), P("chrome", 254 * Mo), P("SearchHost", 187 * Mo), P("Taskmgr", 96 * Mo)],
        },
        new DiskStats
        {
            Name = "Samsung SSD 990 EVO Plus 1TB", Free = 428.6e9, Used = 571.1e9, ReadRate = 12.4e6, WriteRate = 3.1e6, TotalRead = 18.42e12, TotalWritten = 12.75e12, TemperatureC = 38, HealthPercent = 99,
            Top = [P("chrome", 8.2e6, 1.9e6), P("firefox", 3.4e6, 740 * Ko), P("explorer", 612 * Ko, 318 * Ko), P("SearchHost", 184 * Ko, 96 * Ko), P("svchost", 28 * Ko, 41 * Ko)],
        },
        new NetStats
        {
            Name = "Realtek Gaming 2.5GbE", UploadRate = 214 * Ko, DownloadRate = 4.8e6, Online = true, LatencyMs = 8.42, JitterMs = 1.16, Connectivity = [.. Enumerable.Repeat(true, 90)],
            TotalUpload = 1.36e9, TotalDownload = 18.7e9, NetworkName = "Maison", InterfaceName = "Ethernet", InterfaceUp = true,
            MacAddress = "00:00:5e:00:53:01", LocalIp = "192.168.1.24", PublicIp = "203.0.113.42", CountryCode = "FR", ProcessRatesAvailable = true,
            Top = [P("chrome", 3.9e6, 142 * Ko), P("firefox", 812 * Ko, 58 * Ko), P("svchost", 74 * Ko, 9 * Ko), P("explorer", 12 * Ko, 3 * Ko), P("SearchHost", 2 * Ko, 1 * Ko), P("MsMpEng", 0, 1 * Ko), P("dwm", 0), P("Taskmgr", 0)],
        },
        new GpuStats
        {
            Name = "NVIDIA GeForce RTX 4070 SUPER", Load = 34, VideoDecodeLoad = 12, MemoryUsed = 4.31 * Go, MemoryPercent = 36, RefreshRate = 165,
            Top = [P("chrome", 19.4), P("dwm", 11.2), P("firefox", 2.6), P("explorer", 0.8), P("SearchHost", 0.2), P("Taskmgr", 0.1), P("notepad", 0), P("svchost", 0)],
        });

    static Snapshot Mac() => new(
        new CpuStats
        {
            Name = "Apple M1", Total = 21, System = 7, User = 14, Uptime = new TimeSpan(12, 4, 48, 0), FrequencyMHz = 1893,
            Cores = [new(48, true), new(41, true), new(33, true), new(26, true), new(31, false), new(17, false), new(9, false), new(4, false)],
            Efficiency = new(37, 1742), Performance = new(15, 2044), Load1 = 2.38, Load5 = 2.11, Load15 = 1.94,
            Top = [P("Safari", 38.4), P("WindowServer", 21.7), P("Music", 9.2), P("Finder", 4.6), P("Mail", 3.1), P("kernel_task", 2.4), P("Notes", 0.8), P("TaskbarStats", 0.7)],
        },
        new RamStats
        {
            Name = "16 Go LPDDR4", App = 6.84 * Go, Wired = 2.12 * Go, Compressed = 1.28 * Go, Used = 10.24 * Go, Free = 5.76 * Go, Swap = 0,
            PressurePercent = 31, Pressure = MemoryPressure.Normal,
            Top = [P("Safari", 1126 * Mo), P("WindowServer", 688 * Mo), P("Mail", 412 * Mo), P("Music", 367 * Mo), P("Photos", 341 * Mo), P("Finder", 214 * Mo), P("Notes", 158 * Mo), P("Calendar", 121 * Mo)],
        },
        new DiskStats
        {
            Name = "APPLE SSD AP0512Q", Free = 211.8e9, Used = 282.6e9, ReadRate = 6.4e6, WriteRate = 1.2e6, TotalRead = 21.6e12, TotalWritten = 14.3e12, TemperatureC = 31, HealthPercent = 99,
            Top = [P("Safari", 4.1e6, 820 * Ko), P("Photos", 1.6e6, 214 * Ko), P("Mail", 420 * Ko, 96 * Ko), P("Music", 210 * Ko, 0), P("Finder", 38 * Ko, 12 * Ko)],
        },
        new NetStats
        {
            Name = "Wi-Fi", UploadRate = 96 * Ko, DownloadRate = 2.7e6, Online = true, LatencyMs = 11.84, JitterMs = 1.92, Connectivity = [.. Enumerable.Repeat(true, 90)],
            TotalUpload = 864.1e6, TotalDownload = 9.42e9, NetworkName = "Wi-Fi", InterfaceName = "Wi-Fi", InterfaceUp = true,
            MacAddress = "00:00:5e:00:53:02", LocalIp = "192.168.1.31", PublicIp = "203.0.113.42", CountryCode = "FR", ProcessRatesAvailable = true,
            Top = [P("Safari", 2.3e6, 71 * Ko), P("Music", 318 * Ko, 6 * Ko), P("Mail", 42 * Ko, 14 * Ko), P("Photos", 12 * Ko, 4 * Ko), P("Calendar", 1 * Ko, 0)],
        },
        new GpuStats
        {
            Name = "Apple M1", Load = 27, VideoDecodeLoad = null, MemoryUsed = 3.12 * Go, MemoryPercent = 20, RefreshRate = 60,
            Top = [P("WindowServer", 16.8), P("Safari", 8.9), P("Photos", 1.2), P("Music", 0.3), P("Finder", 0.2), P("Mail", 0.1), P("Notes", 0), P("Calendar", 0)],
        });

    static ProcessStat P(string name, double value, double value2 = 0) => new(++_pid, name, Program(name), value, value2);

    static int _pid;

    /// <summary>Where this program is on the computer that takes the pictures, for its icon.</summary>
    static string? Program(string name)
    {
        string[] folders = OperatingSystem.IsMacOS()
            ? ["/Applications", "/System/Applications", "/System/Library/CoreServices"]
            : [@"C:\Windows", @"C:\Windows\System32", @"C:\Program Files\Google\Chrome\Application", @"C:\Program Files\Mozilla Firefox"];
        if (name == "TaskbarStats") return Environment.ProcessPath;
        return folders.Select(folder => Path.Combine(folder, name + (OperatingSystem.IsMacOS() ? ".app" : ".exe"))).FirstOrDefault(path => File.Exists(path) || Directory.Exists(path));
    }

    /// <summary>The minutes before the numbers above.</summary>
    public static Histories History()
    {
        var random = new Random(4);
        var h = new Histories();
        var (cpu, ram, disk, net, gpu) = (Data.Cpu, Data.Ram, Data.Disk, Data.Net, Data.Gpu);
        double work = 0, film = 0;
        for (int i = 0; i < UI.History.Length; i++)
        {
            double Spike(double power) => Math.Pow(random.NextDouble(), power);
            // Work comes in waves, with short peaks on top.
            work = 0.86 * work + 0.14 * (random.NextDouble() < 0.07 ? 9 : 0.4);
            film = 0.9 * film + 0.1 * (random.NextDouble() < 0.07 ? 8 : 0.5);
            h.Cpu.Push(Math.Min(96, cpu.Total * (0.3 + 0.7 * work) + 22 * Spike(6)));
            h.Gpu.Push(Math.Min(96, gpu.Load * (0.35 + 0.6 * film) + 10 * Spike(6)));
            h.GpuMemory.Push(gpu.MemoryPercent * (0.86 + 0.12 * film));
            h.Ram.Push(ram.UsedPercent - 5 + 7.0 * i / UI.History.Length + 1.6 * random.NextDouble());
            // Shorter, so that the peaks stay clear of the maximum written on the left.
            if (i < 60) continue;
            h.DiskRead.Push(disk.ReadRate * work * 0.5 + 180e6 * Spike(16));
            h.DiskWrite.Push(disk.WriteRate * work * 0.5 + 64e6 * Spike(18));
            h.Download.Push(net.DownloadRate * film * 0.8 + 9e6 * Spike(9));
            h.Upload.Push(net.UploadRate * film * 0.8 + 900e3 * Spike(12));
        }
        h.Push(Data);
        return h;
    }
}

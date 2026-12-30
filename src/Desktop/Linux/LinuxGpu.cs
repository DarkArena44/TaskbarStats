using System.Runtime.InteropServices;
using System.Text;
using TaskbarStats.Metrics;

namespace TaskbarStats.Linux;

/// <summary>NVIDIA cards through their own library; the others through the files of the kernel.</summary>
internal sealed class LinuxGpu
{
    private readonly Nvml? _nvidia = Nvml.Open();
    private readonly string? _card = Card();
    private readonly Clock _clock = new();
    private Dictionary<string, double> _busy = [];
    private readonly Dictionary<string, (int Pid, string Client)> _files = [];
    private long _nextLook;

    /// <summary>The card with the most memory, or else the first one.</summary>
    private static string? Card() => !Directory.Exists("/sys/class/drm") ? null :
        Directory.EnumerateDirectories("/sys/class/drm", "card*")
            .Where(c => !Path.GetFileName(c).Contains('-'))
            .Select(c => c + "/device").Order()
            .MaxBy(d => LinuxMachine.Number(LinuxMachine.Read(d + "/mem_info_vram_total")));

    public (GpuStats, Dictionary<int, double>) Sample()
    {
        double rate = X11.RefreshRate();
        if (_nvidia?.Sample() is { } nvidia) return (nvidia.Stats with { RefreshRate = rate }, nvidia.Load);
        if (_card is null) return (new GpuStats { RefreshRate = rate }, []);

        var (engines, load) = Engines();
        double used = LinuxMachine.Number(LinuxMachine.Read(_card + "/mem_info_vram_used")), total = LinuxMachine.Number(LinuxMachine.Read(_card + "/mem_info_vram_total"));
        string busy = LinuxMachine.Read(_card + "/gpu_busy_percent");
        return (new GpuStats
        {
            Name = LinuxMachine.PciName(_card),
            // Intel gives no total: the engine that the visible programs use most.
            Load = busy != "" ? LinuxMachine.Number(busy) : engines.Where(e => !e.Key.Contains("video")).Select(e => e.Value).DefaultIfEmpty().Max(),
            VideoDecodeLoad = engines.Count == 0 ? null : engines.Where(e => e.Key.Contains("video") || e.Key.Contains("dec")).Select(e => e.Value).DefaultIfEmpty().Max(),
            MemoryUsed = used,
            MemoryPercent = total > 0 ? 100 * used / total : 0,
            RefreshRate = rate,
        }, load);
    }

    /// <summary>Time spent by the engines of the card for each program of this user, in percent.</summary>
    private (Dictionary<string, double> Engines, Dictionary<int, double> Load) Engines()
    {
        if (Environment.TickCount64 >= _nextLook)
        {
            _nextLook = Environment.TickCount64 + 10_000;
            FindFiles();
        }
        double seconds = _clock.Lap();
        var next = new Dictionary<string, double>();
        var engines = new Dictionary<string, double>();
        var load = new Dictionary<int, double>();
        var seen = new HashSet<string>();
        foreach (var (file, (pid, _)) in _files)
        {
            var lines = LinuxMachine.Read(file).Split('\n');
            string client = Array.Find(lines, l => l.StartsWith("drm-client-id:")) ?? "";
            // One program can open the same client several times.
            if (client == "" || !seen.Add(pid + client)) continue;
            foreach (string line in lines)
            {
                // drm-engine-render:	25662044495 ns
                if (!line.StartsWith("drm-engine-") || !line.EndsWith(" ns")) continue;
                int colon = line.IndexOf(':');
                string engine = line[11..colon], key = $"{pid} {client} {engine}";
                double busy = next[key] = LinuxMachine.Number(line[(colon + 1)..^3]);
                if (seconds <= 0 || !_busy.TryGetValue(key, out double before)) continue;
                double percent = Math.Clamp((busy - before) / 1e9 / seconds * 100, 0, 100);
                engines[engine] = Math.Min(100, engines.GetValueOrDefault(engine) + percent);
                load[pid] = Math.Min(100, Math.Max(load.GetValueOrDefault(pid), percent));
            }
        }
        _busy = next;
        return (engines, load);
    }

    private void FindFiles()
    {
        _files.Clear();
        foreach (string process in Directory.EnumerateDirectories("/proc"))
        {
            if (!int.TryParse(process.AsSpan(6), out int pid)) continue;
            try
            {
                foreach (var file in new DirectoryInfo(process + "/fd").EnumerateFiles())
                    if (file.LinkTarget?.StartsWith("/dev/dri/") == true) _files[$"{process}/fdinfo/{file.Name}"] = (pid, "");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* of another user, or ended */ }
        }
    }
}

/// <summary>The library that comes with the NVIDIA driver.</summary>
internal sealed unsafe class Nvml
{
    private readonly nint _library, _device;
    private readonly string? _name;
    private ulong _lastSample;

    public static Nvml? Open() => NativeLibrary.TryLoad("libnvidia-ml.so.1", out nint library) && new Nvml(library) is { _device: not 0 } nvml ? nvml : null;

    private nint Get(string name) => NativeLibrary.TryGetExport(_library, name, out nint f) ? f : throw new EntryPointNotFoundException(name);

    private Nvml(nint library)
    {
        _library = library;
        nint device = 0;
        if (((delegate* unmanaged<int>)Get("nvmlInit_v2"))() != 0) return;
        if (((delegate* unmanaged<uint, nint*, int>)Get("nvmlDeviceGetHandleByIndex_v2"))(0, &device) != 0) return;
        byte* name = stackalloc byte[96];
        if (((delegate* unmanaged<nint, byte*, uint, int>)Get("nvmlDeviceGetName"))(device, name, 96) == 0) _name = Hardware.Clean(Marshal.PtrToStringUTF8((nint)name));
        if (_name is not null && !_name.StartsWith("NVIDIA")) _name = "NVIDIA " + _name;
        _device = device;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessSample { public uint Pid; public ulong Time; public uint Gpu, Memory, Encoder, Decoder; }

    /// <summary>Null when the driver has stopped answering, for example after its update.</summary>
    public (GpuStats Stats, Dictionary<int, double> Load)? Sample()
    {
        uint* use = stackalloc uint[2];
        if (((delegate* unmanaged<nint, uint*, int>)Get("nvmlDeviceGetUtilizationRates"))(_device, use) != 0) return null;
        ulong* memory = stackalloc ulong[3]; // total, free, used
        bool known = ((delegate* unmanaged<nint, ulong*, int>)Get("nvmlDeviceGetMemoryInfo"))(_device, memory) == 0;
        uint decode, period;
        bool decodes = ((delegate* unmanaged<nint, uint*, uint*, int>)Get("nvmlDeviceGetDecoderUtilization"))(_device, &decode, &period) == 0;

        var load = new Dictionary<int, double>();
        uint count = 256;
        var samples = new ProcessSample[count];
        fixed (ProcessSample* first = samples)
            if (((delegate* unmanaged<nint, ProcessSample*, uint*, ulong, int>)Get("nvmlDeviceGetProcessUtilization"))(_device, first, &count, _lastSample) != 0) count = 0;
        foreach (var sample in samples.AsSpan(0, (int)Math.Min(count, 256)))
        {
            if (sample.Gpu > 100) continue; // filler
            load[(int)sample.Pid] = sample.Gpu;
            _lastSample = Math.Max(_lastSample, sample.Time);
        }
        return (new GpuStats
        {
            Name = _name,
            Load = Math.Min(100, use[0]),
            VideoDecodeLoad = decodes ? decode : null,
            MemoryUsed = known ? memory[2] : 0,
            MemoryPercent = known && memory[0] > 0 ? 100.0 * memory[2] / memory[0] : 0,
        }, load);
    }
}

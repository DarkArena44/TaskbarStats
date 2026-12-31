using System.Diagnostics;
using TaskbarStats.Mac;

namespace TaskbarStats.Metrics;

public sealed class Sampler : IDisposable
{
    private readonly object _lock = new();
    private readonly Machine _machine = new();
    private readonly ProcessTable _processes = new();
    private readonly NetCollector _net = new();
    private CpuStats _cpu = new();
    private RamStats _ram = new();
    private DiskStats _disk = new();
    private NetStats _netStats = new();
    private GpuStats _gpu = new();
    private Dictionary<int, double> _gpuLoads = [];
    private int _samples;
    private long _detailed;
    private bool _disposed;

    /// <summary>A panel is open. Otherwise what only a panel shows is read every five seconds, and every thirty while the mouse is away.</summary>
    public volatile bool IsWatched;

    /// <summary>The mouse is close to the strip: a panel may open.</summary>
    public volatile bool IsNear;

    /// <summary>Once a second.</summary>
    public Snapshot Sample()
    {
        lock (_lock)
        {
            if (_disposed) return Last;
            bool details = IsWatched || ++_samples <= 3 || Stopwatch.GetElapsedTime(_detailed).TotalSeconds > (IsNear ? 4.5 : 29.5);
            // A tool tells about the programs of others: less often while nobody looks.
            if (details) ReadDetails(IsWatched || _samples <= 3 ? 5_000 : 29_000);
            Try(() => _machine.Cpu(details) with { Top = details ? CpuTop : _cpu.Top }, ref _cpu);
            Try(() => _machine.Ram() with { Top = details ? RamTop : _ram.Top }, ref _ram);
            Try(() => _machine.Disk(IsWatched) with { Top = details ? DiskTop : _disk.Top }, ref _disk);
            Try(() => _net.Sample(_processes, details), ref _netStats);
            Try(() => _machine.Gpu() with { Top = details ? GpuTop : _gpu.Top }, ref _gpu);
            return Last;
        }
    }

    /// <summary>For a panel that opens: programs and frequencies of this instant, with the rest of the last second.</summary>
    public Snapshot Refresh()
    {
        lock (_lock)
        {
            // Speeds need some time between two readings.
            if (_disposed || Stopwatch.GetElapsedTime(_detailed).TotalSeconds < 0.5) return Last;
            ReadDetails(5_000);
            Try(() => _machine.Refresh(_cpu) with { Top = CpuTop }, ref _cpu);
            Try(() => _ram with { Top = RamTop }, ref _ram);
            Try(() => _disk with { Top = DiskTop }, ref _disk);
            Try(() => _netStats with { Top = _net.Tops(_processes) }, ref _netStats);
            Try(() => _gpu with { Top = GpuTop }, ref _gpu);
            return Last;
        }
    }

    private Snapshot Last => new(_cpu, _ram, _disk, _netStats, _gpu);

    private ProcessStat[] CpuTop => _processes.Top(8, p => p.Cpu);
    private ProcessStat[] RamTop => _processes.Top(8, p => p.PrivateBytes);
    private ProcessStat[] DiskTop => _processes.Top(5, p => p.ReadRate, p => p.WriteRate, skipIdle: true);
    private ProcessStat[] GpuTop => _processes.Top(8, p => _gpuLoads.GetValueOrDefault(p.Pid), skipIdle: true);

    private void ReadDetails(int othersEvery)
    {
        _detailed = Stopwatch.GetTimestamp();
        try { _processes.Update(othersEvery); }
        catch (Exception e) { Trace.WriteLine($"Processes: {e}"); }
        try { _gpuLoads = _machine.GpuLoads(); }
        catch (Exception e)
        {
            _gpuLoads = [];
            Trace.WriteLine($"Graphics: {e}");
        }
    }

    /// <summary>A failed metric shows zeros instead of stopping the others or freezing on old values.</summary>
    private static void Try<T>(Func<T> collect, ref T last) where T : new()
    {
        try { last = collect(); }
        catch (Exception e)
        {
            last = new T();
            Trace.WriteLine($"Metrics: {e}");
        }
    }

    /// <summary>The traffic of each process.</summary>
    public bool WatchTraffic { set => _net.Watching = value; }

    public void ResetNetworkTotals() => _net.ResetTotals();

    public void RefreshPublicIp() => _net.RefreshPublicIp();

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _net.Dispose();
        }
    }
}

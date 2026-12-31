using System.Diagnostics;

namespace TaskbarStats.Metrics;

public sealed class Sampler : IDisposable
{
    private readonly object _lock = new();
    private readonly Pdh _often = new(), _seldom = new();
    private readonly ProcessTable _processes = new();
    private readonly CpuCollector _cpu;
    private readonly RamCollector _ram = new();
    private readonly DiskCollector _disk;
    private readonly NetCollector _net = new();
    private readonly GpuCollector _gpu;

    private CpuStats _lastCpu = new();
    private RamStats _lastRam = new();
    private DiskStats _lastDisk = new();
    private NetStats _lastNet = new();
    private GpuStats _lastGpu = new();
    private int _samples;
    private long _detailed;
    private bool _disposed;

    /// <summary>A panel is open. Otherwise what only a panel shows is read every five seconds, and every thirty while the mouse is away.</summary>
    public volatile bool IsWatched;

    /// <summary>The mouse is close to the strip: a panel may open.</summary>
    public volatile bool IsNear;

    public Sampler()
    {
        _cpu = new CpuCollector(_seldom);
        _disk = new DiskCollector(_often);
        _gpu = new GpuCollector(_often);
    }

    /// <summary>Once a second.</summary>
    public Snapshot Sample()
    {
        lock (_lock)
        {
            if (_disposed) return Last;
            bool details = IsWatched || ++_samples <= 3 || Stopwatch.GetElapsedTime(_detailed).TotalSeconds > (IsNear ? 4.5 : 29.5);
            if (details) ReadDetails();
            _often.Collect();
            Try(() => _cpu.Sample(_processes, details), ref _lastCpu);
            Try(() => _ram.Sample(_processes, details), ref _lastRam);
            Try(() => _disk.Sample(_processes, details), ref _lastDisk);
            Try(() => _net.Sample(_processes, details), ref _lastNet);
            Try(() => _gpu.Sample(_processes, details), ref _lastGpu);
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
            ReadDetails();
            Try(() => _cpu.Refresh(_lastCpu, _processes), ref _lastCpu);
            Try(() => _lastRam with { Top = _ram.Tops(_processes) }, ref _lastRam);
            Try(() => _lastDisk with { Top = _disk.Tops(_processes) }, ref _lastDisk);
            Try(() => _lastNet with { Top = _net.Tops(_processes) }, ref _lastNet);
            Try(() => _lastGpu with { Top = _gpu.Tops(_processes) }, ref _lastGpu);
            return Last;
        }
    }

    private Snapshot Last => new(_lastCpu, _lastRam, _lastDisk, _lastNet, _lastGpu);

    private void ReadDetails()
    {
        _detailed = Stopwatch.GetTimestamp();
        try { _processes.Update(); }
        catch (Exception e) { Trace.WriteLine($"Processes: {e}"); }
        _seldom.Collect();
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

    public void ResetNetworkTotals() => _net.ResetTotals();

    public void RefreshPublicIp() => _net.RefreshPublicIp();

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _net.Dispose();
            _disk.Dispose();
            _ram.Dispose();
            _often.Dispose();
            _seldom.Dispose();
        }
    }
}

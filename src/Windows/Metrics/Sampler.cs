using System.Diagnostics;

namespace TaskbarStats.Metrics;

public sealed class Sampler : IDisposable
{
    private readonly object _lock = new();
    private readonly Pdh _pdh = new();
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
    private bool _disposed;

    public Sampler()
    {
        _cpu = new CpuCollector(_pdh);
        _disk = new DiskCollector(_pdh);
        _gpu = new GpuCollector(_pdh);
    }

    public Snapshot Sample()
    {
        lock (_lock)
        {
            if (!_disposed)
            {
                try { _processes.Update(); }
                catch (Exception e) { Trace.WriteLine($"Processes: {e}"); }
                _pdh.Collect();
                Try(() => _cpu.Sample(_processes), ref _lastCpu);
                Try(() => _ram.Sample(_processes), ref _lastRam);
                Try(() => _disk.Sample(_processes), ref _lastDisk);
                Try(() => _net.Sample(_processes), ref _lastNet);
                Try(() => _gpu.Sample(_processes), ref _lastGpu);
            }
            return new Snapshot(_lastCpu, _lastRam, _lastDisk, _lastNet, _lastGpu);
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
            _pdh.Dispose();
            _processes.Dispose();
        }
    }
}

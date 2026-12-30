using System.Diagnostics;

namespace TaskbarStats.Metrics;

public sealed class Sampler : IDisposable
{
    private readonly object _lock = new();
    private readonly ProcessTable _processes = new();
    private readonly NetCollector _net = new();
    private CpuStats _cpu = new();
    private RamStats _ram = new();
    private DiskStats _disk = new();
    private NetStats _netStats = new();
    private GpuStats _gpu = new();
    private bool _disposed;

    public Snapshot Sample()
    {
        lock (_lock)
        {
            if (!_disposed)
            {
                var machine = Machine.Current;
                try { _processes.Update(); }
                catch (Exception e) { Trace.WriteLine($"Processes: {e}"); }
                Try(() => machine.Cpu() with { Top = _processes.Top(8, p => p.Cpu) }, ref _cpu);
                Try(() => machine.Ram() with { Top = _processes.Top(8, p => p.PrivateBytes) }, ref _ram);
                Try(() => machine.Disk() with { Top = _processes.Top(5, p => p.ReadRate, p => p.WriteRate, skipIdle: true) }, ref _disk);
                Try(() => _net.Sample(_processes), ref _netStats);
                Try(() =>
                {
                    var (stats, load) = machine.Gpu();
                    return stats with { Top = _processes.Top(8, p => load.GetValueOrDefault(p.Pid), skipIdle: true) };
                }, ref _gpu);
            }
            return new Snapshot(_cpu, _ram, _disk, _netStats, _gpu);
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

    /// <summary>The traffic of each process costs a tool started every second or two: only while someone looks at it.</summary>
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
            Machine.Current.Dispose();
        }
    }
}

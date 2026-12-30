using System.Diagnostics;

namespace TaskbarStats.Metrics;

/// <summary>Seconds since the previous call, 0 on the first one.</summary>
internal sealed class Clock
{
    private long _last;

    public double Lap()
    {
        long now = Stopwatch.GetTimestamp();
        double seconds = _last == 0 ? 0 : (now - _last) / (double)Stopwatch.Frequency;
        _last = now;
        return seconds;
    }
}

internal sealed class Proc
{
    public int Pid;
    public long Created;
    public string Name = "";
    public double Cpu;          // % of one core
    public double PrivateBytes;
    public double ReadRate;
    public double WriteRate;
}

internal sealed partial class ProcessTable
{
    private const string Compression = "Memory Compression";
    private readonly Clock _clock = new();
    private readonly Dictionary<(int, long), string?> _paths = [];
    private List<Proc> _processes = [];

    /// <summary>Forgets the paths of programs that have ended.</summary>
    private void Keep(List<Proc> processes)
    {
        _processes = processes;
        var alive = processes.Select(p => (p.Pid, p.Created)).ToHashSet();
        foreach (var key in _paths.Keys.Where(k => !alive.Contains(k)).ToList()) _paths.Remove(key);
    }

    public ProcessStat[] Top(int count, Func<Proc, double> value, Func<Proc, double>? value2 = null, bool skipIdle = false) =>
        _processes
            .Where(p => p.Name != Compression)
            .Select(p => (Process: p, Value: value(p), Value2: value2?.Invoke(p) ?? 0))
            .Where(x => !skipIdle || x.Value + x.Value2 > 0)
            .OrderByDescending(x => x.Value + x.Value2)
            .Take(count)
            .Select(x => new ProcessStat(x.Process.Pid, x.Process.Name, PathOf(x.Process), x.Value, x.Value2) { Created = x.Process.Created })
            .ToArray();

    private string? PathOf(Proc process)
    {
        var key = (process.Pid, process.Created);
        if (_paths.TryGetValue(key, out string? path)) return path;
        path = ReadPath(process.Pid);
        _paths[key] = path;
        return path;
    }
}
